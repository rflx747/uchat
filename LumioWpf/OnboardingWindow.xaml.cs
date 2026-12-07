using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using LumioWpf.Views;
using Microsoft.Win32;

namespace LumioWpf;

public partial class OnboardingWindow : Window
{
    private readonly string username;
    private string avatarPath = "";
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
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true
        };

        if (picker.ShowDialog(this) != true)
            return;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(picker.FileName);
            image.EndInit();

            AvatarPreview.ImageSource = image;
            AvatarInitial.Visibility = Visibility.Collapsed;
            avatarPath = picker.FileName;
        }
        catch
        {
            System.Windows.MessageBox.Show(
                "Unable to open this image.");
        }
    }

    private void RemoveAvatar_Click(object sender, RoutedEventArgs e)
    {
        avatarPath = "";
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

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (step < 3)
        {
            step++;
            UpdateStep();
            return;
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

        DialogResult = true;
    }
}