using System.IO;
using NAudio.Wave;

namespace LumioWpf;

public sealed class VoiceAudioService : IDisposable
{
    private readonly object _sync = new();

    private WaveIn? _waveIn;
    private WaveFileWriter? _writer;
    private string? _recordingPath;
    private DateTime _recordingStartedUtc;
    private TaskCompletionSource<bool>? _recordingStoppedTcs;

    private WaveOut? _waveOut;
    private AudioFileReader? _audioReader;
    private int _playingMessageId = -1;
    private bool _disposed;

    public bool IsRecording { get; private set; }
    public int PlayingMessageId => _playingMessageId;
    public bool IsPlaying => _waveOut?.PlaybackState == PlaybackState.Playing;

    public TimeSpan RecordingElapsed =>
        IsRecording ? DateTime.UtcNow - _recordingStartedUtc : TimeSpan.Zero;

    public TimeSpan CurrentPosition => _audioReader?.CurrentTime ?? TimeSpan.Zero;
    public TimeSpan CurrentDuration => _audioReader?.TotalTime ?? TimeSpan.Zero;

    public event Action<int>? PlaybackEnded;
    public event Action<float>? RecordingLevelChanged;

    public void StartRecording()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        StopPlayback();

        if (WaveIn.DeviceCount == 0)
            throw new InvalidOperationException("No microphone detected.");

        lock (_sync)
        {
            if (IsRecording)
                return;

            string tempDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Lumio",
                "VoiceTemp");
            Directory.CreateDirectory(tempDir);

            string fileName = $"voice_{DateTime.Now:yyyyMMdd_HHmmss}.wav";
            _recordingPath = Path.Combine(tempDir, fileName);

            var format = new WaveFormat(16000, 16, 1);
            _waveIn = new WaveIn
            {
                WaveFormat = format,
                BufferMilliseconds = 50
            };
            _writer = new WaveFileWriter(_recordingPath, format);
            _recordingStoppedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            _waveIn.DataAvailable += OnRecordingDataAvailable;
            _waveIn.RecordingStopped += OnRecordingStopped;

            _recordingStartedUtc = DateTime.UtcNow;
            IsRecording = true;
            _waveIn.StartRecording();
        }
    }

    public async Task<(string FilePath, TimeSpan Duration)?> StopRecordingAsync()
    {
        TaskCompletionSource<bool>? tcs;
        WaveIn? waveIn;
        string? path;
        TimeSpan duration;

        lock (_sync)
        {
            if (!IsRecording)
                return null;

            IsRecording = false;
            waveIn = _waveIn;
            tcs = _recordingStoppedTcs;
            path = _recordingPath;
            duration = DateTime.UtcNow - _recordingStartedUtc;
        }

        try
        {
            waveIn?.StopRecording();
            if (tcs != null)
                await Task.WhenAny(tcs.Task, Task.Delay(1500));
        }
        catch
        {
        }

        CleanupRecorder(deleteFile: false);

        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;

        return (path, duration);
    }

    public void CancelRecording()
    {
        WaveIn? waveIn;
        lock (_sync)
        {
            IsRecording = false;
            waveIn = _waveIn;
        }

        try
        {
            waveIn?.StopRecording();
        }
        catch
        {
        }

        CleanupRecorder(deleteFile: true);
    }

    public bool TogglePlayback(int messageId, string filePath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_playingMessageId == messageId && _waveOut != null && _audioReader != null)
        {
            if (_waveOut.PlaybackState == PlaybackState.Playing)
            {
                _waveOut.Pause();
                return false;
            }

            if (_audioReader.CurrentTime >= _audioReader.TotalTime - TimeSpan.FromMilliseconds(100))
                _audioReader.CurrentTime = TimeSpan.Zero;

            _waveOut.Play();
            return true;
        }

        StopPlayback();

        var reader = new AudioFileReader(filePath);
        var waveOut = new WaveOut();
        waveOut.Init(reader);

        _audioReader = reader;
        _waveOut = waveOut;
        _playingMessageId = messageId;

        waveOut.PlaybackStopped += OnWaveOutPlaybackStopped;
        waveOut.Play();
        return true;
    }

    public void Seek(int messageId, double ratio)
    {
        if (_playingMessageId != messageId || _audioReader == null)
            return;

        double clamped = Math.Clamp(ratio, 0.0, 1.0);
        var total = _audioReader.TotalTime;
        if (total > TimeSpan.Zero)
            _audioReader.CurrentTime = TimeSpan.FromSeconds(total.TotalSeconds * clamped);
    }

    public void StopPlayback()
    {
        var waveOut = _waveOut;
        var reader = _audioReader;
        int prevId = _playingMessageId;

        _waveOut = null;
        _audioReader = null;
        _playingMessageId = -1;

        if (waveOut != null)
        {
            waveOut.PlaybackStopped -= OnWaveOutPlaybackStopped;
            try { waveOut.Stop(); } catch { }
            try { waveOut.Dispose(); } catch { }
        }

        if (reader != null)
        {
            try { reader.Dispose(); } catch { }
        }

        if (prevId > 0)
            PlaybackEnded?.Invoke(prevId);
    }

    public static TimeSpan TryGetDuration(string filePath)
    {
        try
        {
            using var reader = new AudioFileReader(filePath);
            return reader.TotalTime;
        }
        catch
        {
            return TimeSpan.Zero;
        }
    }

    private void OnRecordingDataAvailable(object? sender, WaveInEventArgs e)
    {
        lock (_sync)
        {
            if (!IsRecording || _writer == null)
                return;

            _writer.Write(e.Buffer, 0, e.BytesRecorded);
        }

        if (e.BytesRecorded >= 2)
        {
            float max = 0f;
            for (int i = 0; i < e.BytesRecorded - 1; i += 2)
            {
                short sample = BitConverter.ToInt16(e.Buffer, i);
                float level = Math.Abs(sample / 32768f);
                if (level > max)
                    max = level;
            }
            RecordingLevelChanged?.Invoke(max);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _recordingStoppedTcs?.TrySetResult(true);
    }

    private void CleanupRecorder(bool deleteFile)
    {
        WaveIn? waveIn;
        WaveFileWriter? writer;
        string? path;

        lock (_sync)
        {
            waveIn = _waveIn;
            writer = _writer;
            path = _recordingPath;

            _waveIn = null;
            _writer = null;
            _recordingPath = null;
            _recordingStoppedTcs = null;
            IsRecording = false;
        }

        if (waveIn != null)
        {
            waveIn.DataAvailable -= OnRecordingDataAvailable;
            waveIn.RecordingStopped -= OnRecordingStopped;
            try { waveIn.Dispose(); } catch { }
        }

        if (writer != null)
        {
            try { writer.Flush(); } catch { }
            try { writer.Dispose(); } catch { }
        }

        if (deleteFile && !string.IsNullOrEmpty(path))
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }
    }

    private void OnWaveOutPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (!ReferenceEquals(sender, _waveOut))
            return;

        bool reachedEnd = _audioReader != null &&
                          _audioReader.TotalTime > TimeSpan.Zero &&
                          _audioReader.CurrentTime >= _audioReader.TotalTime - TimeSpan.FromMilliseconds(150);

        if (reachedEnd || e.Exception != null)
            StopPlayback();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        CancelRecording();
        StopPlayback();
    }
}
