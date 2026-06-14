using Microsoft.Maui.Controls;
using System;
using System.Linq;

namespace Agent.UI.Maui;

public partial class HistoryPage : ContentPage
{
    private readonly string _type; // "URL" or "CV"
    public string PageTitle => $"{_type} History";
    
    public event Action<string> OnItemSelectedEvent;

    public HistoryPage(string type)
    {
        InitializeComponent();
        _type = type;
        BindingContext = this;
        LoadData();
    }

    private void LoadData()
    {
        HistoryCollectionView.ItemsSource = _type == "URL" ? HistoryManager.GetUrls() : HistoryManager.GetCvs();
    }

    private async void OnItemSelected(object sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is string selectedItem)
        {
            OnItemSelectedEvent?.Invoke(selectedItem);
            // De-select so it can be clicked again if needed
            HistoryCollectionView.SelectedItem = null;
            await Navigation.PopModalAsync();
        }
    }

    private void OnDeleteClicked(object sender, EventArgs e)
    {
        if (sender is Button button && button.CommandParameter is string item)
        {
            if (_type == "URL") HistoryManager.RemoveUrl(item);
            else HistoryManager.RemoveCv(item);
            LoadData();
        }
    }

    private async void OnClearAllClicked(object sender, EventArgs e)
    {
        bool confirm = await DisplayAlert("Clear All", $"Are you sure you want to clear all {_type} history?", "Yes", "No");
        if (confirm)
        {
            if (_type == "URL") HistoryManager.ClearUrls();
            else HistoryManager.ClearCvs();
            LoadData();
        }
    }

    private async void OnCloseClicked(object sender, EventArgs e)
    {
        await Navigation.PopModalAsync();
    }
}
