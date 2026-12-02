using System;
using System.Windows;

namespace LumioWpf;

public partial class AddEventWindow : Window
{
    public DateTime EventDate { get; }

public AddEventWindow(DateTime selectedDate)
    {
        InitializeComponent();

        EventDate = selectedDate.Date;

        for (int hour = 0; hour < 24; hour++)
        {
            for (int minute = 0; minute < 60; minute += 15)
            {
                string time = $"{hour:00}:{minute:00}";

                StartTimeInput.Items.Add(time);
                EndTimeInput.Items.Add(time);
            }
        }

        StartTimeInput.SelectedItem = "09:00";
        EndTimeInput.SelectedItem = "10:00";

        Loaded += (_, _) => EventNameInput.Focus();
    }
}
