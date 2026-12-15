using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;
using System.Windows;

namespace LumioWpf.Services
{
    public static class NotificationSoundService
    {
        private static SoundPlayer? _player;
        private static Stream? _stream;

        public static void Play()
        {
            try
            {
                if (_player is null)
                {
                    var info = Application.GetResourceStream(
                        new Uri("pack://application:,,,/Sounds/notificationsound.wav"));

                    if (info?.Stream is null)
                        return;

                    _stream = info.Stream;
                    _player = new SoundPlayer(_stream);
                    _player.Load();
                }

                _player.Play();
            }
            catch
            {
            }
        }
    }
}
