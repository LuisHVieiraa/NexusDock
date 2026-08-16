using System.Collections.Generic;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NexusDock;

public partial class DockView : System.Windows.Controls.UserControl
{
    private readonly ConfigService _configService;
    private readonly DockProfilesService _profilesService;
    private DockProfilesState _profiles;
    private readonly DockShellForm _shell;
    private DockConfig _config;

    private System.Windows.Point _dragStart;
    private int _dragIndex = -1;

    // Custom mouse-driven reorder state.
    private bool _reorderActive;
    private int _reorderSourceIndex = -1;
    private int _reorderTargetIndex = -1;
    private FrameworkElement? _reorderSourceElement;
    private System.Windows.Point _reorderStartPoint;
    private double _reorderSlotHeight = 74.0;

    private readonly Dictionary<FrameworkElement, TransformGroup> _reorderTransforms = new();

    private readonly System.Windows.Threading.DispatcherTimer _timer = new()
    {
        Interval = TimeSpan.FromSeconds(1.2)
    };

    private readonly System.Windows.Threading.DispatcherTimer _backdropTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(300)
    };

    private bool _capturingBackdrop;

    private readonly System.Windows.Threading.DispatcherTimer _tooltipTimer = new()
    {
        Interval = TimeSpan.FromSeconds(2)
    };

    private Popup? _tooltipPopup;
    private FrameworkElement? _tooltipTarget;
    private DockItem? _tooltipItem;

    public DockView(
        DockShellForm shell,
        ConfigService configService,
        DockProfilesService profilesService,
        DockProfilesState profiles,
        DockConfig config)
    {
        InitializeComponent();

        _shell = shell;
        _configService = configService;
        _profilesService = profilesService;
        _profiles = profiles;
        _config = config;

        Loaded += (_, _) =>
        {
            ItemsPanel.PreviewMouseMove += ReorderPanel_MouseMove;
            ItemsPanel.PreviewMouseLeftButtonUp += ReorderPanel_MouseLeftButtonUp;
            var startupDockId = GetStartupDockId();
        if (!string.IsNullOrWhiteSpace(startupDockId) &&
            _profiles.Docks.Any(x => x.Id == startupDockId) &&
            _profiles.ActiveDockId != startupDockId)
        {
            _profiles.ActiveDockId = startupDockId;
            var startupProfile = _profiles.Docks.First(x => x.Id == startupDockId);
            _config.Items = DockProfilesService.CloneItems(startupProfile.Items);
            _profilesService.Save(_profiles);
            _configService.Save(_config);
        }

        RenderItems();
            _timer.Start();
            _backdropTimer.Start();
            CaptureBackdrop();
        };

        Unloaded += (_, _) =>
        {
            _timer.Stop();
            _backdropTimer.Stop();
        };

        _timer.Tick += (_, _) => RefreshRunningState();
        _tooltipTimer.Tick += (_, _) =>
        {
            _tooltipTimer.Stop();
            ShowAnimatedTooltip();
        };
        _backdropTimer.Tick += (_, _) => CaptureBackdrop();
    }

    private void CaptureBackdrop()
    {
        if (_capturingBackdrop || !IsLoaded || ActualWidth <= 1 || ActualHeight <= 1)
            return;

        _capturingBackdrop = true;

        try
        {
            var point = PointToScreen(new System.Windows.Point(0, 0));

            var source = PresentationSource.FromVisual(this);
            var toDevice = source?.CompositionTarget?.TransformToDevice
                ?? System.Windows.Media.Matrix.Identity;

            int width = Math.Max(1, (int)Math.Round(ActualWidth * toDevice.M11));
            int height = Math.Max(1, (int)Math.Round(ActualHeight * toDevice.M22));
            int x = (int)Math.Round(point.X);
            int y = (int)Math.Round(point.Y);

            // Temporarily hide only the visual host so CopyFromScreen sees what is behind it.
            // The AppBar reservation remains active.
            var hwnd = new WindowInteropHelper(Window.GetWindow(this)).Handle;
            var form = System.Windows.Forms.Control.FromHandle(hwnd)
                as System.Windows.Forms.Form;

            double previousOpacity = 1.0;

            if (form is not null)
            {
                previousOpacity = form.Opacity;
                form.Opacity = 0.01;
                System.Windows.Forms.Application.DoEvents();
            }

            try
            {
                using var bitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(
                        x,
                        y,
                        0,
                        0,
                        new System.Drawing.Size(width, height),
                        System.Drawing.CopyPixelOperation.SourceCopy);
                }

                IntPtr hBitmap = bitmap.GetHbitmap();

                try
                {
                    var sourceBitmap = Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        System.Windows.Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());

                    sourceBitmap.Freeze();
                    BackdropImage.Source = sourceBitmap;
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
            finally
            {
                if (form is not null)
                    form.Opacity = previousOpacity;
            }
        }
        catch
        {
            // Keep the previous frame if a capture fails.
        }
        finally
        {
            _capturingBackdrop = false;
        }
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    public void UpdateConfig(DockConfig config)
    {
        _config = config;
        RenderItems();
    }

    private void ScheduleTooltip(FrameworkElement target, DockItem item)
    {
        HideAnimatedTooltip();

        _tooltipTarget = target;
        _tooltipItem = item;
        _tooltipTimer.Stop();
        _tooltipTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_config.TooltipDelayMs, 250, 5000));
        _tooltipTimer.Start();
    }

    private void ShowAnimatedTooltip()
    {
        if (_tooltipTarget is null ||
            _tooltipItem is null ||
            !_tooltipTarget.IsMouseOver)
            return;

        var icon = new System.Windows.Controls.Image
        {
            Source = IconService.GetIcon(_tooltipItem),
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);

        var title = new TextBlock
        {
            Text = _tooltipItem.Name,
            Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(246, 249, 252)),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 220,
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new Grid();
        row.ColumnDefinitions.Add(
            new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        icon.Margin = new Thickness(0, 0, 9, 0);

        Grid.SetColumn(icon, 0);
        Grid.SetColumn(title, 1);

        row.Children.Add(icon);
        row.Children.Add(title);

        var gradient = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1)
        };

        gradient.GradientStops.Add(
            new GradientStop(
                System.Windows.Media.Color.FromArgb(252, 29, 34, 41),
                0));

        gradient.GradientStops.Add(
            new GradientStop(
                System.Windows.Media.Color.FromArgb(252, 18, 22, 28),
                1));

        var card = new Border
        {
            Background = gradient,
            BorderBrush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(58, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8, 12, 8),
            Child = row,
            Opacity = 0,
            RenderTransform = new TranslateTransform(8, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(0, 0, 0),
                BlurRadius = 18,
                ShadowDepth = 3,
                Opacity = 0.42
            }
        };

        var popup = new Popup
        {
            PlacementTarget = _tooltipTarget,
            Placement = PlacementMode.Left,
            HorizontalOffset = -12,
            AllowsTransparency = true,
            StaysOpen = true,
            Child = card
        };

        _tooltipPopup = popup;
        popup.IsOpen = true;

        card.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(
                0,
                1,
                TimeSpan.FromMilliseconds(170))
            {
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            });

        if (card.RenderTransform is TranslateTransform move)
        {
            move.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(
                    8,
                    0,
                    TimeSpan.FromMilliseconds(190))
                {
                    EasingFunction = new CubicEase
                    {
                        EasingMode = EasingMode.EaseOut
                    }
                });
        }
    }

    private void HideAnimatedTooltip()
    {
        _tooltipTimer.Stop();
        _tooltipTarget = null;
        _tooltipItem = null;

        if (_tooltipPopup is null)
            return;

        var popup = _tooltipPopup;
        _tooltipPopup = null;

        if (popup.Child is Border card)
        {
            var fade = new DoubleAnimation(
                card.Opacity,
                0,
                TimeSpan.FromMilliseconds(110));

            fade.Completed += (_, _) => popup.IsOpen = false;
            card.BeginAnimation(OpacityProperty, fade);
        }
        else
        {
            popup.IsOpen = false;
        }
    }

    private ContextMenu CreateDockContextMenu()
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("DockContextMenuStyle"),
            Placement = System.Windows.Controls.Primitives.PlacementMode.Left,
            HorizontalOffset = -6,
            StaysOpen = false
        };

        return menu;
    }

    private void AttachDockMenu(ContextMenu menu, FrameworkElement target)
    {
        menu.PlacementTarget = target;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Left;
        menu.HorizontalOffset = -6;
        menu.VerticalOffset = 0;
    }

    private MenuItem CreateDockMenuItem(string header)
    {
        return new MenuItem
        {
            Header = header,
            Style = (Style)FindResource("DockMenuItemStyle")
        };
    }

    private Separator CreateDockSeparator()
    {
        return new Separator
        {
            Style = (Style)FindResource("DockSeparatorStyle")
        };
    }

    private void RenderItems()
    {
        ItemsPanel.Children.Clear();
        _reorderTransforms.Clear();

        for (int i = 0; i < _config.Items.Count; i++)
        {
            int index = i;
            var item = _config.Items[index];

            var root = new Grid
            {
                Height = 70,
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = System.Windows.Input.Cursors.Hand,
                AllowDrop = true,
                RenderTransform = new TranslateTransform()
            };
var hover = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = System.Windows.Media.Brushes.Transparent,
                Margin = new Thickness(3, 2, 3, 2)
            };

            var marker = new Border
            {
                Width = 4,
                Height = 30,
                CornerRadius = new CornerRadius(2),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 74, 54)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Tag = "marker"
            };

            var image = new System.Windows.Controls.Image
            {
                Width = 56,
                Height = 56,
                Stretch = Stretch.Uniform,
                Source = IconService.GetIcon(item)
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

            root.Children.Add(hover);
            root.Children.Add(marker);
            root.Children.Add(image);

            root.MouseEnter += (_, _) =>
            {
                hover.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(34, 255, 255, 255));

                var a = new DoubleAnimation(56, 59, TimeSpan.FromMilliseconds(120));
                image.BeginAnimation(WidthProperty, a);
                image.BeginAnimation(HeightProperty, a);
            };

            root.MouseLeave += (_, _) =>
            {
                hover.Background = System.Windows.Media.Brushes.Transparent;

                var a = new DoubleAnimation(59, 56, TimeSpan.FromMilliseconds(120));
                image.BeginAnimation(WidthProperty, a);
                image.BeginAnimation(HeightProperty, a);
            };

            root.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    LaunchOrFocus(item);
                    e.Handled = true;
                    return;
                }

                _dragStart = e.GetPosition(root);
                _dragIndex = index;
            };

            root.MouseMove += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || _dragIndex != index)
                    return;

                if (_reorderActive)
                    return;

                var p = e.GetPosition(root);

                if (Math.Abs(p.X - _dragStart.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(p.Y - _dragStart.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    BeginReorder(root, index);
                    e.Handled = true;
                }
            };

            root.DragEnter += (_, e) => ExternalDragEnter(root, e);
            root.Drop += (_, e) => ExternalDrop(root, e);

            root.MouseEnter += (_, _) => ScheduleTooltip(root, item);
            root.MouseLeave += (_, _) => HideAnimatedTooltip();

            var menu = CreateDockContextMenu();

            var remove = CreateDockMenuItem("🗑  Remover");
            remove.Click += (_, _) =>
            {
                _config.Items.RemoveAt(index);
                SaveRender();
            };

            menu.Items.Add(remove);
            AttachDockMenu(menu, root);
            root.ContextMenu = menu;

            ItemsPanel.Children.Add(root);
        }

        RefreshRunningState();
    }

    private void BeginReorder(FrameworkElement sourceElement, int sourceIndex)
    {
        if (_reorderActive ||
            sourceIndex < 0 ||
            sourceIndex >= ItemsPanel.Children.Count)
            return;

        HideAnimatedTooltip();

        // Reorder must stay responsive. Pause the expensive software-glass capture
        // while the pointer is moving.
        _backdropTimer.Stop();
        _tooltipTimer.Stop();

        _reorderActive = true;
        _reorderSourceIndex = sourceIndex;
        _reorderTargetIndex = sourceIndex;
        _reorderSourceElement = sourceElement;
        _reorderStartPoint = Mouse.GetPosition(ItemsPanel);

        double measured = sourceElement.ActualHeight +
                          sourceElement.Margin.Top +
                          sourceElement.Margin.Bottom;

        if (measured > 1)
            _reorderSlotHeight = measured;

        sourceElement.Opacity = 0.88;
        Panel.SetZIndex(sourceElement, 100);
        EnsureReorderTransform(sourceElement);

        Mouse.Capture(ItemsPanel, CaptureMode.SubTree);
    }

    private void ReorderPanel_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_reorderActive ||
            _reorderSourceElement is null ||
            e.LeftButton != MouseButtonState.Pressed)
            return;

        var mouse = e.GetPosition(ItemsPanel);

        double rawOffset = mouse.Y - _reorderStartPoint.Y;

        double minOffset = -_reorderSourceIndex * _reorderSlotHeight;
        double maxOffset =
            (ItemsPanel.Children.Count - 1 - _reorderSourceIndex) * _reorderSlotHeight;

        double dragOffset = Math.Clamp(rawOffset, minOffset, maxOffset);

        SetTranslateY(_reorderSourceElement, dragOffset, animated: false);

        int target = FindClosestReorderTarget(mouse.Y);

        if (target != _reorderTargetIndex)
        {
            _reorderTargetIndex = target;
            AnimateNeighborGap();
        }

        e.Handled = true;
    }

    private void ReorderPanel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_reorderActive)
            return;

        int source = _reorderSourceIndex;
        int target = _reorderTargetIndex;

        bool changed =
            source >= 0 &&
            target >= 0 &&
            source < _config.Items.Count &&
            target < _config.Items.Count &&
            source != target;

        if (!changed)
        {
            EndReorderVisuals();
            e.Handled = true;
            return;
        }

        CommitReorderWithoutRender(source, target);

        // Do NOT snap back to the original slot.
        // Let the dragged tile settle directly into its chosen destination.
        if (_reorderSourceElement is not null)
        {
            double settleOffset = (target - source) * _reorderSlotHeight;
            SetTranslateY(_reorderSourceElement, settleOffset, animated: true);
            _reorderSourceElement.Opacity = 1.0;
        }

        var settleTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(105)
        };

        settleTimer.Tick += (_, _) =>
        {
            settleTimer.Stop();

            Mouse.Capture(null);

            _reorderActive = false;
            _reorderSourceIndex = -1;
            _reorderTargetIndex = -1;
            _reorderSourceElement = null;
            _dragIndex = -1;

            RenderItems();

            if (IsLoaded)
                _backdropTimer.Start();
        };

        settleTimer.Start();

        e.Handled = true;
    }

    private int FindClosestReorderTarget(double mouseY)
    {
        if (_reorderSourceIndex < 0 || ItemsPanel.Children.Count == 0)
            return _reorderSourceIndex;

        // Use the source slot as the stable origin. We derive the destination by
        // how many full slots the pointer has crossed. This avoids feedback loops
        // from already-translated neighbour elements.
        double delta = mouseY - _reorderStartPoint.Y;

        int slotDelta = 0;

        if (Math.Abs(delta) >= _reorderSlotHeight * 0.32)
        {
            slotDelta = (int)Math.Round(
                delta / _reorderSlotHeight,
                MidpointRounding.AwayFromZero);
        }

        return Math.Clamp(
            _reorderSourceIndex + slotDelta,
            0,
            ItemsPanel.Children.Count - 1);
    }

    private void AnimateNeighborGap()
    {
        if (!_reorderActive)
            return;

        for (int i = 0; i < ItemsPanel.Children.Count; i++)
        {
            if (ItemsPanel.Children[i] is not FrameworkElement element)
                continue;

            if (i == _reorderSourceIndex)
                continue;

            double targetOffset = 0;

            if (_reorderSourceIndex < _reorderTargetIndex &&
                i > _reorderSourceIndex &&
                i <= _reorderTargetIndex)
            {
                targetOffset = -_reorderSlotHeight;
            }
            else if (_reorderSourceIndex > _reorderTargetIndex &&
                     i >= _reorderTargetIndex &&
                     i < _reorderSourceIndex)
            {
                targetOffset = _reorderSlotHeight;
            }

            SetTranslateY(element, targetOffset, animated: true);
        }
    }

    private void EndReorderVisuals()
    {
        Mouse.Capture(null);

        foreach (var element in ItemsPanel.Children.OfType<FrameworkElement>())
        {
            SetTranslateY(element, 0, animated: true);
            Panel.SetZIndex(element, 0);
        }

        if (_reorderSourceElement is not null)
        {
            _reorderSourceElement.Opacity = 1.0;
        }

        _reorderActive = false;
        _reorderSourceIndex = -1;
        _reorderTargetIndex = -1;
        _reorderSourceElement = null;
        _dragIndex = -1;

        // Resume normal background refresh after the gesture ends.
        if (IsLoaded)
            _backdropTimer.Start();
    }

    private TransformGroup EnsureReorderTransform(FrameworkElement element)
    {
        if (_reorderTransforms.TryGetValue(element, out var cached))
            return cached;

        var group = new TransformGroup();
        group.Children.Add(new ScaleTransform(1, 1));
        group.Children.Add(new TranslateTransform(0, 0));

        element.RenderTransform = group;
        element.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        _reorderTransforms[element] = group;

        return group;
    }

    private void SetTranslateY(
        FrameworkElement element,
        double target,
        bool animated)
    {
        var group = EnsureReorderTransform(element);
        var translate = group.Children.OfType<TranslateTransform>().First();

        if (!animated || !_config.AnimationsEnabled)
        {
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.Y = target;
            return;
        }

        translate.BeginAnimation(
            TranslateTransform.YProperty,
            new DoubleAnimation
            {
                To = target,
                Duration = TimeSpan.FromMilliseconds(90),
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseOut
                },
                FillBehavior = FillBehavior.HoldEnd
            },
            HandoffBehavior.SnapshotAndReplace);
    }

    private void AnimateScale(
        FrameworkElement element,
        double target)
    {
        var group = EnsureReorderTransform(element);
        var scale = group.Children.OfType<ScaleTransform>().First();

        if (!_config.AnimationsEnabled)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = target;
            scale.ScaleY = target;
            return;
        }

        var animation = new DoubleAnimation
        {
            To = target,
            Duration = TimeSpan.FromMilliseconds(130),
            EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseOut
            },
            FillBehavior = FillBehavior.HoldEnd
        };

        scale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            animation,
            HandoffBehavior.SnapshotAndReplace);

        scale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            animation,
            HandoffBehavior.SnapshotAndReplace);
    }

    private void CommitReorderWithoutRender(int source, int target)
    {
        if (source < 0 || target < 0 ||
            source >= _config.Items.Count || target >= _config.Items.Count ||
            source == target)
            return;

        var item = _config.Items[source];
        _config.Items.RemoveAt(source);

        // `target` is already the FINAL visual index chosen by the pointer.
        // Decrementing it when moving downward caused:
        //   +1 slot => no move
        //   +2 slots => only +1 move
        target = Math.Clamp(target, 0, _config.Items.Count);
        _config.Items.Insert(target, item);

        _configService.Save(_config);
    }

    private void Reorder(int source, int target)
    {
        if (source < 0 || target < 0 ||
            source >= _config.Items.Count || target >= _config.Items.Count ||
            source == target)
            return;

        var item = _config.Items[source];
        _config.Items.RemoveAt(source);

        if (source < target)
            target--;

        _config.Items.Insert(target, item);
        SaveRender();
    }

    private void ExternalDragEnter(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void ExternalDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void ExternalDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            return;

        var files = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[];
        if (files is null || files.Length == 0)
            return;

        var active = _profiles.Docks.FirstOrDefault(
            x => x.Id == _profiles.ActiveDockId);

        if (active is null)
            return;

        bool changed = false;

        foreach (var file in files)
        {
            var ext = System.IO.Path.GetExtension(file).ToLowerInvariant();

            if (ext is not ".exe" and not ".lnk" and not ".url")
                continue;

            bool exists = active.Items.Any(x =>
                string.Equals(
                    x.Target,
                    file,
                    StringComparison.OrdinalIgnoreCase));

            if (exists)
                continue;

            active.Items.Add(new DockItem
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(file),
                Target = file
            });

            changed = true;
        }

        if (!changed)
            return;

        // Mirror the current profile into the visible config and persist both.
        _config.Items = DockProfilesService.CloneItems(active.Items);

        _profilesService.Save(_profiles);
        _configService.Save(_config);

        RenderItems();

        e.Effects = System.Windows.DragDropEffects.Copy;
        e.Handled = true;
    }

    private static readonly System.Windows.Media.Brush FooterNormalBrush =
        new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(244, 247, 250));

    private static readonly System.Windows.Media.Brush FooterHoverBrush =
        new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(89, 199, 255));

    private void FooterAdd_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        AddGlyph.Foreground = FooterHoverBrush;
    }

    private void FooterAdd_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        AddGlyph.Foreground = FooterNormalBrush;
    }

    private void FooterAdd_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        OpenAddDialog();
        e.Handled = true;
    }

    private void FooterSettings_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        SettingsGlyph.Foreground = FooterHoverBrush;
    }

    private void FooterSettings_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        SettingsGlyph.Foreground = FooterNormalBrush;
    }

    private void FooterSettings_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            var window = new SettingsWindow(this);
            window.Show();
        }
        catch (Exception ex)
        {
            var root = ex.GetBaseException();

            System.Windows.MessageBox.Show(
                "Não foi possível abrir as Configurações do NexusDock.\n\n" +
                root.Message +
                "\n\nTipo: " + root.GetType().FullName,
                "NexusDock — Configurações",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }

        e.Handled = true;
    }

    private void DockSwitcher_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        DockSwitcherGlyph.Foreground = FooterHoverBrush;
    }

    private void DockSwitcher_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        DockSwitcherGlyph.Foreground = FooterNormalBrush;
    }

    private void DockSwitcher_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var menu = CreateDockContextMenu();

        foreach (var profile in _profiles.Docks)
        {
            var item = CreateDockMenuItem(profile.Name);
            item.IsCheckable = true;
            item.IsChecked = profile.Id == _profiles.ActiveDockId;

            string id = profile.Id;
            item.Click += (_, _) => SwitchDock(id);

            menu.Items.Add(item);
        }

        menu.Items.Add(CreateDockSeparator());

        var manage = CreateDockMenuItem("Gerenciar docks...");
        manage.Click += (_, _) =>
        {
            var window = new SettingsWindow(this);
            window.Show();
        };

        menu.Items.Add(manage);

        AttachDockMenu(menu, DockSwitcherHitArea);
        DockSwitcherHitArea.ContextMenu = menu;
        menu.IsOpen = true;

        e.Handled = true;
    }

    private void OpenAddDialog()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Programas e atalhos|*.exe;*.lnk;*.url|Todos os arquivos|*.*"
        };

        if (dialog.ShowDialog() != true)
            return;

        _config.Items.Add(new DockItem
        {
            Name = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName),
            Target = dialog.FileName
        });
            // External Explorer/Desktop drop must belong to the CURRENT dock.
            SyncActiveDockFromConfig();

        SaveRender();
    }

    private void OpenSettingsMenu()
    {
        var menu = CreateDockContextMenu();

        var header = CreateDockMenuItem("Largura da dock");
        header.IsEnabled = false;
        menu.Items.Add(header);
        menu.Items.Add(CreateDockSeparator());

        foreach (var w in new[] { 88, 92, 96, 104 })
        {
            int width = w;

            var mi = CreateDockMenuItem($"{width}px");
            mi.IsCheckable = true;
            mi.IsChecked = _config.Width == width;

            mi.Click += (_, _) =>
            {
                _config.Width = width;
                _configService.Save(_config);
                _shell.ApplyDockWidth();
            };

            menu.Items.Add(mi);
        }

        menu.Items.Add(CreateDockSeparator());

        var exit = CreateDockMenuItem("Fechar NexusDock");
        exit.Click += (_, _) => _shell.Close();
        menu.Items.Add(exit);

        AttachDockMenu(menu, SettingsHitArea);
        menu.IsOpen = true;
    }

    private void LaunchOrFocus(DockItem item)
    {
        if (TryGetRunning(item, out var p) && p is not null)
        {
            try
            {
                p.Refresh();

                if (p.MainWindowHandle != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(p.MainWindowHandle, NativeMethods.SW_RESTORE);
                    NativeMethods.SetForegroundWindow(p.MainWindowHandle);
                    return;
                }
            }
            catch { }
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = item.Target,
                Arguments = item.Arguments ?? "",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "NexusDock");
        }
    }

    private void RefreshRunningState()
    {
        for (int i = 0; i < ItemsPanel.Children.Count && i < _config.Items.Count; i++)
        {
            if (ItemsPanel.Children[i] is not Grid root)
                continue;

            var marker = root.Children
                .OfType<Border>()
                .FirstOrDefault(x => Equals(x.Tag, "marker"));

            if (marker is not null)
                marker.Visibility = TryGetRunning(_config.Items[i], out _)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
    }

    private static bool TryGetRunning(DockItem item, out Process? process)
    {
        process = null;

        var exe = IconService.ResolveShortcutTarget(item.Target);
        if (string.IsNullOrWhiteSpace(exe))
            return false;

        var name = System.IO.Path.GetFileNameWithoutExtension(exe);

        try
        {
            process = Process.GetProcessesByName(name)
                .OrderByDescending(p =>
                {
                    try { return p.MainWindowHandle != IntPtr.Zero; }
                    catch { return false; }
                })
                .FirstOrDefault();

            return process is not null;
        }
        catch
        {
            return false;
        }
    }

    private void SaveRender()
    {
        SyncActiveDockFromConfig();
        _configService.Save(_config);
        _profilesService.Save(_profiles);
        RenderItems();
    }

    private void AddItemToCurrentDock(DockItem item)
    {
        // There is only one source of truth for an external desktop/explorer drop:
        // the profile currently marked as active.
        var active = _profiles.Docks.FirstOrDefault(
            x => x.Id == _profiles.ActiveDockId);

        if (active is null)
            return;

        bool exists = active.Items.Any(x =>
            string.Equals(x.Target, item.Target, StringComparison.OrdinalIgnoreCase));

        if (!exists)
            active.Items.Add(item);

        _config.Items = DockProfilesService.CloneItems(active.Items);

        _profilesService.Save(_profiles);
        _configService.Save(_config);
        RenderItems();
    }

    private void SyncActiveDockFromConfig()
    {
        var active = _profiles.Docks.FirstOrDefault(
            x => x.Id == _profiles.ActiveDockId);

        if (active is null)
            return;

        active.Items = DockProfilesService.CloneItems(_config.Items);
    }

    public IReadOnlyList<DockProfile> GetDockProfiles() => _profiles.Docks;

    public DockProfile GetActiveDock()
    {
        return _profiles.Docks.First(x => x.Id == _profiles.ActiveDockId);
    }

    public int GetDockWidth() => _config.Width;

    public void SetDockWidth(int width)
    {
        _config.Width = width;
        _configService.Save(_config);
        _shell.ApplyDockWidth();
    }

    public void SwitchDock(string id)
    {
        if (_profiles.ActiveDockId == id)
            return;

        SyncActiveDockFromConfig();

        var target = _profiles.Docks.FirstOrDefault(x => x.Id == id);
        if (target is null)
            return;

        _profiles.ActiveDockId = id;
        _config.Items = DockProfilesService.CloneItems(target.Items);

        _profilesService.Save(_profiles);
        _configService.Save(_config);

        RenderItems();
    }

    public string CreateDock(string name)
    {
        SyncActiveDockFromConfig();

        var profile = new DockProfile
        {
            Name = name,
            Items = new List<DockItem>()
        };

        _profiles.Docks.Add(profile);
        _profiles.ActiveDockId = profile.Id;
        _config.Items = new List<DockItem>();

        _profilesService.Save(_profiles);
        _configService.Save(_config);

        RenderItems();
        return profile.Id;
    }

    public string DuplicateDock(string id)
    {
        SyncActiveDockFromConfig();

        var source = _profiles.Docks.FirstOrDefault(x => x.Id == id);
        if (source is null)
            return _profiles.ActiveDockId;

        var duplicate = new DockProfile
        {
            Name = source.Name + " (cópia)",
            Items = DockProfilesService.CloneItems(source.Items)
        };

        _profiles.Docks.Add(duplicate);
        _profilesService.Save(_profiles);

        return duplicate.Id;
    }

    public void MoveOrCopyItemBetweenDocks(
        string sourceDockId,
        string targetDockId,
        DockItem item,
        bool copy)
    {
        SyncActiveDockFromConfig();

        var source = _profiles.Docks.FirstOrDefault(x => x.Id == sourceDockId);
        var target = _profiles.Docks.FirstOrDefault(x => x.Id == targetDockId);

        if (source is null || target is null)
            return;

        var sourceItem = source.Items.FirstOrDefault(x =>
            x.Target == item.Target &&
            x.Name == item.Name);

        if (sourceItem is null)
            return;

        bool targetAlreadyHasItem = target.Items.Any(x =>
            string.Equals(
                x.Target,
                sourceItem.Target,
                StringComparison.OrdinalIgnoreCase));

        if (!targetAlreadyHasItem)
        {
            target.Items.Add(new DockItem
            {
                Name = sourceItem.Name,
                Target = sourceItem.Target,
                Arguments = sourceItem.Arguments,
                IconPath = sourceItem.IconPath
            });
        }

        if (!copy && sourceDockId != targetDockId)
            source.Items.Remove(sourceItem);

        // If the active dock participated, update the visible config immediately.
        if (_profiles.ActiveDockId == sourceDockId)
        {
            _config.Items = DockProfilesService.CloneItems(source.Items);
        }
        else if (_profiles.ActiveDockId == targetDockId)
        {
            _config.Items = DockProfilesService.CloneItems(target.Items);
        }

        _profilesService.Save(_profiles);
        _configService.Save(_config);
        RenderItems();
    }

    private string StartupDockFile =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NexusDock",
            "startup-dock.txt");

    public string GetStartupDockId()
    {
        try
        {
            return System.IO.File.Exists(StartupDockFile)
                ? System.IO.File.ReadAllText(StartupDockFile).Trim()
                : "";
        }
        catch { return ""; }
    }

    public void SetStartupDock(string id)
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(StartupDockFile);
            if (!string.IsNullOrWhiteSpace(dir))
                System.IO.Directory.CreateDirectory(dir);

            System.IO.File.WriteAllText(StartupDockFile, id ?? "");
        }
        catch { }
    }

    public void SwitchRelativeDock(int delta)
    {
        SyncActiveDockFromConfig();

        if (_profiles.Docks.Count < 2)
            return;

        int current = _profiles.Docks.FindIndex(x => x.Id == _profiles.ActiveDockId);
        if (current < 0)
            current = 0;

        int next = (current + delta) % _profiles.Docks.Count;
        if (next < 0)
            next += _profiles.Docks.Count;

        SwitchDock(_profiles.Docks[next].Id);
    }

    public void RenameDock(string id, string name)
    {
        var profile = _profiles.Docks.FirstOrDefault(x => x.Id == id);
        if (profile is null)
            return;

        profile.Name = name;
        _profilesService.Save(_profiles);
    }

    public void DeleteDock(string id)
    {
        if (_profiles.Docks.Count <= 1)
            return;

        SyncActiveDockFromConfig();

        var profile = _profiles.Docks.FirstOrDefault(x => x.Id == id);
        if (profile is null)
            return;

        bool wasActive = _profiles.ActiveDockId == id;
        _profiles.Docks.Remove(profile);

        if (wasActive)
        {
            var next = _profiles.Docks[0];
            _profiles.ActiveDockId = next.Id;
            _config.Items = DockProfilesService.CloneItems(next.Items);
        }

        _profilesService.Save(_profiles);
        _configService.Save(_config);

        RenderItems();
    }

    public int GetTooltipDelayMs() => _config.TooltipDelayMs;
    public bool GetAnimationsEnabled() => _config.AnimationsEnabled;
    public bool GetAcrylicEnabled() => _config.AcrylicEnabled;
    public bool GetStartWithWindows() => _config.StartWithWindows;

    public void SetTooltipDelayMs(int ms)
    {
        _config.TooltipDelayMs = Math.Clamp(ms, 250, 5000);
        _configService.Save(_config);
    }

    public void SetAnimationsEnabled(bool enabled)
    {
        _config.AnimationsEnabled = enabled;
        _configService.Save(_config);
    }

    public void SetAcrylicEnabled(bool enabled)
    {
        _config.AcrylicEnabled = enabled;
        _configService.Save(_config);
        _shell.ApplyVisualEffect();
    }

    public void SetStartWithWindows(bool enabled)
    {
        _config.StartWithWindows = enabled;
        _configService.Save(_config);
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key is null) return;
            if (enabled)
                key.SetValue("NEXUS", $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue("NEXUS", false);
        }
        catch { }
    }

    public void OpenDataFolder()
    {
        var dir = System.IO.Path.GetDirectoryName(_configService.ConfigPath);
        if (string.IsNullOrWhiteSpace(dir)) return;
        System.IO.Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }

    public void ExitApplication() => _shell.ExitNexus();

}
