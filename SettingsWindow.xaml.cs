using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NexusDock;

public partial class SettingsWindow : Window
{
    private readonly DockView _dock;
    private readonly NexusUpdateService _updateService = new();
    private NexusUpdateCheckResult? _pendingUpdate;
    private bool _loading;

    private Point _itemDragStart;
    private DockItem? _dragItem;
    private string? _dragSourceDockId;

    public SettingsWindow(DockView dock)
    {
        InitializeComponent();
        _dock = dock;

        if (CurrentVersionText is not null)
            CurrentVersionText.Text = _updateService.CurrentVersion;

        if (UpdateSourceText is not null)
            UpdateSourceText.Text = _updateService.GetRepositoryUrl() ?? "Será definida no instalador/release";

        RefreshAll();
    }

    private void RefreshAll(string? selectDockId = null)
    {
        _loading = true;

        string desiredId =
            selectDockId ??
            (DockList.SelectedItem as ListBoxItem)?.Tag?.ToString() ??
            _dock.GetActiveDock().Id;

        DockList.Items.Clear();

        foreach (var profile in _dock.GetDockProfiles())
        {
            var item = new ListBoxItem
            {
                Content = profile.Name,
                Tag = profile.Id,
                AllowDrop = true
            };

            item.DragOver += DockRow_DragOver;
            item.Drop += DockRow_Drop;

            DockList.Items.Add(item);

            if (profile.Id == desiredId)
                DockList.SelectedItem = item;
        }

        if (DockList.SelectedItem is null && DockList.Items.Count > 0)
            DockList.SelectedIndex = 0;

        StartWindowsCheck.IsChecked = _dock.GetStartWithWindows();
        AnimationsCheck.IsChecked = _dock.GetAnimationsEnabled();
        AcrylicCheck.IsChecked = _dock.GetAcrylicEnabled();

        int delay = _dock.GetTooltipDelayMs();
        foreach (ComboBoxItem ci in TooltipDelayCombo.Items)
            if (int.TryParse(ci.Tag?.ToString(), out int v) && v == delay) TooltipDelayCombo.SelectedItem = ci;

        int width = _dock.GetDockWidth();
        Width88.IsChecked = width == 88;
        Width92.IsChecked = width == 92;
        Width96.IsChecked = width == 96;
        Width104.IsChecked = width == 104;

        RefreshSelectedDock();

        _loading = false;
    }

    private void RefreshSelectedDock()
    {
        DockItemsList.Items.Clear();

        if (DockList.SelectedItem is not ListBoxItem selected ||
            selected.Tag is not string dockId)
            return;

        var profile = _dock.GetDockProfiles()
            .FirstOrDefault(x => x.Id == dockId);

        if (profile is null)
            return;

        SelectedDockName.Text = profile.Name;
        SelectedDockCount.Text = $"{profile.Items.Count} atalhos";

        foreach (var item in profile.Items)
        {
            DockItemsList.Items.Add(new ListBoxItem
            {
                Content = item.Name,
                Tag = item
            });
        }
    }

    private void DockList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
            return;

        RefreshSelectedDock();
    }

    private void NewDock_Click(object sender, RoutedEventArgs e)
    {
        var prompt = new InputPromptWindow(
            "Nova dock",
            "Nome da dock:",
            "Nova dock")
        {
            Owner = this
        };

        if (prompt.ShowDialog() != true)
            return;

        string newId = _dock.CreateDock(prompt.Value);
        RefreshAll(newId);
    }

    private void MoreDock_Click(object sender, RoutedEventArgs e)
    {
        if (DockList.SelectedItem is not ListBoxItem selected ||
            selected.Tag is not string id)
            return;

        var menu = new ContextMenu();

        var activate = new MenuItem { Header = "Ativar esta dock" };
        activate.Click += (_, _) =>
        {
            _dock.SwitchDock(id);
            RefreshAll(id);
        };

        var startup = new MenuItem
        {
            Header = "Definir como dock inicial",
            IsChecked = _dock.GetStartupDockId() == id
        };
        startup.Click += (_, _) =>
        {
            _dock.SetStartupDock(id);
            RefreshAll(id);
        };

        var rename = new MenuItem { Header = "Renomear" };
        rename.Click += (_, _) =>
        {
            var prompt = new InputPromptWindow(
                "Renomear dock",
                "Novo nome:",
                selected.Content?.ToString() ?? "Dock")
            {
                Owner = this
            };

            if (prompt.ShowDialog() == true)
            {
                _dock.RenameDock(id, prompt.Value);
                RefreshAll(id);
            }
        };

        var duplicate = new MenuItem { Header = "Duplicar" };
        duplicate.Click += (_, _) =>
        {
            string newId = _dock.DuplicateDock(id);
            RefreshAll(newId);
        };

        var delete = new MenuItem { Header = "Excluir" };
        delete.Click += (_, _) =>
        {
            if (_dock.GetDockProfiles().Count <= 1)
            {
                MessageBox.Show(
                    "Você precisa manter pelo menos uma dock.",
                    "NEXUS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(
                $"Excluir a dock \"{selected.Content}\"?",
                "NEXUS",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _dock.DeleteDock(id);
                RefreshAll();
            }
        };

        menu.Items.Add(activate);
        menu.Items.Add(startup);
        menu.Items.Add(new Separator());
        menu.Items.Add(rename);
        menu.Items.Add(duplicate);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);

        menu.PlacementTarget = (Button)sender;
        menu.IsOpen = true;
    }

    private void Width_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading ||
            sender is not RadioButton radio ||
            !int.TryParse(radio.Tag?.ToString(), out int width))
            return;

        _dock.SetDockWidth(width);
    }

    private void DockItemsList_PreviewMouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        _itemDragStart = e.GetPosition(DockItemsList);
        _dragItem = null;
        _dragSourceDockId = null;

        var element = DockItemsList.InputHitTest(_itemDragStart)
            as DependencyObject;

        var container = ItemsControl.ContainerFromElement(
            DockItemsList,
            element) as ListBoxItem;

        if (container?.Tag is not DockItem item)
            return;

        if (DockList.SelectedItem is not ListBoxItem dockRow ||
            dockRow.Tag is not string dockId)
            return;

        _dragItem = item;
        _dragSourceDockId = dockId;
    }

    private void DockItemsList_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed ||
            _dragItem is null ||
            string.IsNullOrWhiteSpace(_dragSourceDockId))
            return;

        Point current = e.GetPosition(DockItemsList);

        if (Math.Abs(current.X - _itemDragStart.X) <
                SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _itemDragStart.Y) <
                SystemParameters.MinimumVerticalDragDistance)
            return;

        var data = new DataObject();
        data.SetData("NexusDockItem", _dragItem);
        data.SetData("NexusSourceDockId", _dragSourceDockId);

        DragDrop.DoDragDrop(
            DockItemsList,
            data,
            DragDropEffects.Move | DragDropEffects.Copy);

        _dragItem = null;
        _dragSourceDockId = null;
    }

    private void DockRow_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("NexusDockItem"))
            return;

        e.Effects =
            (Keyboard.Modifiers & ModifierKeys.Control) != 0
                ? DragDropEffects.Copy
                : DragDropEffects.Move;

        e.Handled = true;
    }

    private void DockRow_Drop(object sender, DragEventArgs e)
    {
        if (sender is not ListBoxItem targetRow ||
            targetRow.Tag is not string targetDockId ||
            e.Data.GetData("NexusDockItem") is not DockItem item ||
            e.Data.GetData("NexusSourceDockId") is not string sourceDockId)
            return;

        bool copy =
            (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        _dock.MoveOrCopyItemBetweenDocks(
            sourceDockId,
            targetDockId,
            item,
            copy);

        RefreshAll(targetDockId);

        e.Effects = copy
            ? DragDropEffects.Copy
            : DragDropEffects.Move;

        e.Handled = true;
    }

    private void DockList_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent("NexusDockItem"))
            e.Handled = true;
    }

    private void DockList_Drop(object sender, DragEventArgs e)
    {
        // Individual rows handle the actual drop.
        e.Handled = true;
    }

    private void ActivateDock_Click(object sender, RoutedEventArgs e)
    {
        if (DockList.SelectedItem is ListBoxItem item && item.Tag is string id)
        {
            _dock.SwitchDock(id);
            RefreshAll(id);
        }
    }

    private void StartWindows_Click(object sender, RoutedEventArgs e) => _dock.SetStartWithWindows(StartWindowsCheck.IsChecked == true);
    private void Animations_Click(object sender, RoutedEventArgs e) => _dock.SetAnimationsEnabled(AnimationsCheck.IsChecked == true);
    private void Acrylic_Click(object sender, RoutedEventArgs e) => _dock.SetAcrylicEnabled(AcrylicCheck.IsChecked == true);

    private void TooltipDelay_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TooltipDelayCombo.SelectedItem is not ComboBoxItem item || !int.TryParse(item.Tag?.ToString(), out int ms)) return;
        _dock.SetTooltipDelayMs(ms);
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => _dock.OpenDataFolder();

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Fechar o NEXUS?", "NEXUS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            Close();
            _dock.ExitApplication();
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        InstallUpdateButton.IsEnabled = false;
        UpdateProgress.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "Verificando atualizações...";

        _pendingUpdate = await _updateService.CheckAsync();

        UpdateStatusText.Text = _pendingUpdate.Message;

        if (_pendingUpdate.State == NexusUpdateState.Available)
        {
            InstallUpdateButton.Content =
                $"Baixar versão {_pendingUpdate.AvailableVersion}";
            InstallUpdateButton.IsEnabled = true;
        }

        CheckUpdatesButton.IsEnabled = true;
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null ||
            _pendingUpdate.State != NexusUpdateState.Available)
            return;

        CheckUpdatesButton.IsEnabled = false;
        InstallUpdateButton.IsEnabled = false;
        UpdateProgress.Value = 0;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateStatusText.Text =
            $"Baixando NexusDock {_pendingUpdate.AvailableVersion}...";

        try
        {
            await _updateService.DownloadAsync(
                _pendingUpdate,
                progress =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        UpdateProgress.Value = progress;
                        UpdateStatusText.Text =
                            $"Baixando atualização... {progress}%";
                    });
                });

            UpdateProgress.Value = 100;
            _pendingUpdate.State = NexusUpdateState.Downloaded;
            InstallUpdateButton.Content = "Atualizar e reiniciar";
            InstallUpdateButton.IsEnabled = true;
            UpdateStatusText.Text =
                $"Versão {_pendingUpdate.AvailableVersion} pronta para instalar.";
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text =
                "Falha no download: " + ex.GetBaseException().Message;
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void RestartToUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null)
            return;

        if (_pendingUpdate.State == NexusUpdateState.Downloaded)
        {
            _updateService.ApplyAndRestart(_pendingUpdate);
            return;
        }

        InstallUpdate_Click(sender, e);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
