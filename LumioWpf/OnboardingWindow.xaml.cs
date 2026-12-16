using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using LumioWpf.Services;
using LumioWpf.Views;
using Microsoft.Win32;

namespace LumioWpf;

public partial class OnboardingWindow : Window
{
    private readonly string username;
    private string avatarPath = "";
    private string avatarBase64 = "";
    private int step = 1;

    public OnboardingWindow(string username)
    {
        InitializeComponent();

        this.username = username;
        DisplayNameInput.Text = username;

        AvatarInitial.Text = string.IsNullOrWhiteSpace(username)
            ? "?"
            : username.Substring(0, 1).ToUpper();

        UpdateStep();
    }

    private void UpdateStep()
    {
        ProfileStep.Visibility = step == 1
            ? Visibility.Visible : Visibility.Collapsed;

        CommunityStep.Visibility = step == 2
            ? Visibility.Visible : Visibility.Collapsed;

        WelcomeStep.Visibility = step == 3
            ? Visibility.Visible : Visibility.Collapsed;

        StepText.Text = $"Step {step} of 3";
        StepProgress.Value = step;

        BannerTitle.Text = step switch
        {
            1 => "Make it yours",
            2 => "Find your community",
            _ => "Welcome to Lumio"
        };

        BackButton.Visibility = step > 1
            ? Visibility.Visible : Visibility.Collapsed;

        SkipButton.Visibility = step < 3
            ? Visibility.Visible : Visibility.Collapsed;

        NextButton.Content = step == 3
            ? "Get started" : "Continue";
    }

    private void ChooseAvatar_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",
            CheckFileExists = true
        };

        if (picker.ShowDialog(this) != true)
            return;

        try
        {
            var cropper = new AvatarCropWindow(picker.FileName) { Owner = this };
            if (cropper.ShowDialog() != true || string.IsNullOrEmpty(cropper.EncodedBase64))
                return;

            avatarBase64 = cropper.EncodedBase64;
            AvatarPreview.ImageSource = cropper.PreviewImage;
            AvatarInitial.Visibility = Visibility.Collapsed;

            string tempFile = Path.Combine(Path.GetTempPath(), $"lumio_avatar_{Guid.NewGuid():N}.jpg");
            File.WriteAllBytes(tempFile, Convert.FromBase64String(avatarBase64));
            avatarPath = tempFile;
        }
        catch
        {
            System.Windows.MessageBox.Show(
                this,
                "Unable to open this image.",
                "Lumio");
        }
    }

    private void RemoveAvatar_Click(object sender, RoutedEventArgs e)
    {
        avatarPath = "";
        avatarBase64 = "";
        AvatarPreview.ImageSource = null;
        AvatarInitial.Visibility = Visibility.Visible;
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (step > 1)
            step--;

        UpdateStep();
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        if (step == 1)
        {
            DisplayNameInput.Text = username;
            DescriptionInput.Clear();
            RemoveAvatar_Click(sender, e);
        }

        if (step == 2)
        {
            RoleInput.SelectedIndex = 0;
            UniversityInput.Clear();
            GroupInput.Clear();
        }

        if (step < 3)
            step++;

        UpdateStep();
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        if (step < 3)
        {
            step++;
            UpdateStep();
            return;
        }

        NextButton.IsEnabled = false;
        BackButton.IsEnabled = false;

        try
        {
            if (!string.IsNullOrEmpty(avatarBase64))
            {
                var uploadRes = await UchatClientService.Instance.UploadAvatarAsync(avatarBase64);
                if (!uploadRes.Success)
                {
                    System.Windows.MessageBox.Show(
                        this,
                        uploadRes.Error ?? "Failed to upload avatar.",
                        "Lumio");
                    return;
                }
            }

            string role = RoleInput.SelectedIndex > 0
                ? (RoleInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? ""
                : "";

            ProfileView.InitializeProfile(
                username,
                DisplayNameInput.Text.Trim(),
                DescriptionInput.Text.Trim(),
                role,
                UniversityInput.Text.Trim(),
                GroupInput.Text.Trim(),
                avatarPath);

            await UchatClientService.Instance.UpdateProfileAsync(new Uchat.Shared.Contracts.ProfileDto(
                DisplayNameInput.Text.Trim(),
                DescriptionInput.Text.Trim(),
                role,
                UniversityInput.Text.Trim(),
                GroupInput.Text.Trim()));

            DialogResult = true;
        }
        finally
        {
            NextButton.IsEnabled = true;
            BackButton.IsEnabled = true;
        }
    }
}
