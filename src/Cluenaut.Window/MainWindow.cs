using Cluenaut.Shared;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace Cluenaut.Window;

/// <summary>
/// The status and the settings. It decides nothing: it shows what the tray process says, and tells the
/// tray process what the user asks. Built in code, as the layout is plain.
/// </summary>
public sealed partial class MainWindow : Microsoft.UI.Xaml.Window
{
    private readonly TrayClient _client;
    private readonly TextBlock _setupHeading = Heading("Set up", first: true);
    private readonly TextBlock _setup = Text();
    private readonly TextBlock _connectionWarning = Text();
    private readonly TextBlock _account = Text();
    private readonly Button _accountButton = new() { MinWidth = 140 };
    private readonly TextBlock _connection = Text();
    private readonly TextBlock _version = Text();
    private readonly Button _update = new() { Content = "Update now", Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _activity = Text();
    private readonly Button _quit = new() { Content = "Quit Cluenaut", Margin = new Thickness(0, 24, 0, 0) };
    private readonly TextBlock _options = Text();
    private readonly TextBlock _uploads = Text(top: 12);
    private readonly TextBlock _queue = Text();
    private readonly TextBlock _quota = Text(top: 12);
    private readonly TextBlock _captures = Text();
    private readonly TextBox _key = new() { IsReadOnly = true, MinWidth = 220 };
    private readonly Button _change = new() { Content = "Change", IsEnabled = false };
    private readonly TextBlock _warning = Text();
    private readonly ToggleSwitch _startup = new() { Header = "Start with Windows", OnContent = "On", OffContent = "Off" };
    private readonly TextBox _folder = new() { MinWidth = 420, PlaceholderText = "An absolute path, such as D:\\Captures" };
    private readonly Button _folderChange = new() { Content = "Change" };
    private readonly NumberBox _maxCaptures = new() { Header = "Most captures kept", Minimum = 1, Maximum = CaptureLimits.MaxCaptures, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, MinWidth = 180 };
    private readonly NumberBox _maxMegabytes = new() { Header = "Most space used, in MB", Minimum = 1, Maximum = CaptureLimits.MaxMegabytes, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, MinWidth = 180 };
    private bool _folderFocused;
    private readonly ComboBox _height = new() { Header = "Largest height of a capture", MinWidth = 220 };
    private readonly ToggleSwitch _onlyWithLauncher = new()
    {
        Header = "Only capture while Steam, Epic Games or GOG Galaxy is running",
        OnContent = "On",
        OffContent = "Off",
    };

    private TrayStatus _status = new();
    private bool _recording;
    private HotkeyChord? _pending;
    private bool _showing;

    // Centred on the screen that Windows chose, and no larger than the space that the taskbar leaves, so
    // that no part of it starts off the screen.
    private void PlaceInWorkArea(int width, int height)
    {
        var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
            AppWindow.Id,
            Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;

        width = Math.Min(width, area.Width);
        height = Math.Min(height, area.Height);

        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2,
            width,
            height));
    }

    public MainWindow(TrayClient client)
    {
        _client = client;
        Title = "Cluenaut";
        SetOwnIcon();

        // The material of the Windows 11 title bar, as in Explorer and Notepad. Windows 10 shows the plain one.
        SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();

        // In device pixels, so the size is given in units of 1/96 inch and scaled by this screen.
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        PlaceInWorkArea((int)(820 * scale), (int)(640 * scale));

        _accountButton.Click += (_, _) =>
        {
            var kind = _status.SignIn switch
            {
                SignInState.SignedIn => CommandKind.SignOut,
                SignInState.SigningIn => CommandKind.CancelSignIn,
                _ => CommandKind.SignIn,
            };

            if (kind == CommandKind.SignIn)
            {
                // This window has the foreground, and the tray process opens the browser: without this, Windows
                // lets the browser open behind. The permission ends at the next key or click.
                AllowSetForegroundWindow(AnyProcess);
            }

            _client.Send(new WindowCommand(kind));
        };

        _change.Click += (_, _) => ApplyPending();
        // The tray asks first if captures would be lost, then quits both processes.
        _quit.Click += (_, _) => _client.Send(new WindowCommand(CommandKind.Quit));
        // The tray downloads, checks and installs, and quits: this window closes with it.
        _update.Click += (_, _) => _client.Send(new WindowCommand(CommandKind.UpdateNow));
        _key.PlaceholderText = "No key chosen yet";
        _key.PreviewKeyDown += OnKeyDown;
        _key.GotFocus += (_, _) => StartRecording();
        _key.LostFocus += (_, _) => StopRecording();

        _onlyWithLauncher.Toggled += (_, _) =>
        {
            if (!_showing)
            {
                _client.Send(new WindowCommand(CommandKind.SetOnlyWithLauncher, Flag: _onlyWithLauncher.IsOn));
            }
        };

        _folder.GotFocus += (_, _) => _folderFocused = true;
        _folder.LostFocus += (_, _) => _folderFocused = false;
        _folderChange.Click += (_, _) =>
        {
            // Opens at the folder in use, which the box shows unless the user has typed another.
            var chosen = FolderDialog.Pick(WinRT.Interop.WindowNative.GetWindowHandle(this), _folder.Text.Trim());
            if (chosen is not null)
            {
                _folder.Text = chosen;
                _client.Send(new WindowCommand(CommandKind.SetCapturesFolder, Text: chosen));
            }
        };

        void SendLimits()
        {
            if (!_showing && !double.IsNaN(_maxCaptures.Value) && !double.IsNaN(_maxMegabytes.Value))
            {
                _client.Send(new WindowCommand(
                    CommandKind.SetCaptureLimits,
                    Number: (int)_maxCaptures.Value,
                    Number2: (int)_maxMegabytes.Value));
            }
        }

        _maxCaptures.ValueChanged += (_, _) => SendLimits();
        _maxMegabytes.ValueChanged += (_, _) => SendLimits();

        _height.Items.Add("Original (no resizing)");

        foreach (var height in CaptureHeight.Choices)
        {
            _height.Items.Add($"{height} pixels");
        }

        _height.SelectionChanged += (_, _) =>
        {
            // Item 0 is Original; the others follow the choices.
            if (!_showing && _height.SelectedIndex >= 0)
            {
                int? chosen = _height.SelectedIndex == 0 ? null : CaptureHeight.Choices[_height.SelectedIndex - 1];
                _client.Send(new WindowCommand(CommandKind.SetMaxHeight, Number: chosen));
            }
        };

        _startup.Toggled += (_, _) =>
        {
            if (!_showing)
            {
                _client.Send(new WindowCommand(CommandKind.SetStartWithWindows, Flag: _startup.IsOn));
            }
        };

        _warning.Foreground = _connectionWarning.Foreground =
            (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCautionBrush"];

        // Like Windows Settings: the pages on the left, the chosen one beside them.
        var status = Page(
            _setupHeading,
            _setup,
            Heading("Connection"),
            _connectionWarning,
            _account,
            _accountButton,
            _connection,
            _version,
            _update,
            Heading("Uploads"),
            _queue,
            _uploads,
            _quota,
            Heading("Captures on this PC"),
            _captures,
            _quit);

        var activity = Page(
            Heading("Activity", first: true),
            new TextBlock
            {
                Text = "What Cluenaut told you lately, newest first.",
                TextWrapping = TextWrapping.Wrap,
            },
            _activity);

        var settings = Page(
            Heading("Capture key", first: true),
            new TextBlock
            {
                Text = "Press this key in a game to capture its window. The game still receives it. To change it, click the box, press the key or combination you want, then choose Change.",
                TextWrapping = TextWrapping.Wrap,
            },
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { _key, _change },
            },
            _warning,
            _onlyWithLauncher,
            Heading("Image size"),
            new TextBlock
            {
                Text = "A capture taller than this is scaled down to it, keeping its shape. A smaller one is left alone. It applies to the captures you take afterwards.",
                TextWrapping = TextWrapping.Wrap,
            },
            _height,
            Heading("Captures folder"),
            new TextBlock
            {
                Text = "Captures wait here until the server has them. You can lower the limits: beyond them, captures are refused.",
                TextWrapping = TextWrapping.Wrap,
            },
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { _folder, _folderChange },
            },
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 16,
                Children = { _maxCaptures, _maxMegabytes },
            },
            Heading("Settings from the web app"),
            _options,
            Heading("Windows"),
            _startup);

        var pages = new Dictionary<string, UIElement> { ["status"] = status, ["activity"] = activity, ["settings"] = settings };
        var host = new ContentControl { Content = status, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var navigation = new NavigationView
        {
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsSettingsVisible = false,
            OpenPaneLength = 200,
            Content = host,
        };

        navigation.MenuItems.Add(Item("Status", "status", Symbol.View));
        navigation.MenuItems.Add(Item("Activity", "activity", Symbol.Message));
        navigation.FooterMenuItems.Add(Item("Settings", "settings", Symbol.Setting));
        navigation.SelectedItem = navigation.MenuItems[0];
        navigation.SelectionChanged += (_, e) =>
        {
            if (e.SelectedItem is NavigationViewItem { Tag: string tag } && pages.TryGetValue(tag, out var page))
            {
                host.Content = page;
            }
        };

        // The content runs up into the title bar, as in Explorer and Notepad, so that the bar has the theme
        // and the material of the window: left to Windows, it is drawn light over this dark content.
        var titleBar = new TextBlock
        {
            Text = "Cluenaut",
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0),
        };
        var frame = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(32) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
            },
        };
        Grid.SetRow(navigation, 1);
        frame.Children.Add(titleBar);
        frame.Children.Add(navigation);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(titleBar);
        Content = frame;

        Show(_status);
    }

    /// <summary>Shows what the tray process sent. Called on the UI thread.</summary>
    public void Show(TrayStatus status)
    {
        _status = status;
        _showing = true;

        _setup.Text = string.Join('\n', status.Setup.Select(step => "• " + step));
        _setup.Visibility = _setupHeading.Visibility = status.Setup.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _account.Text = status.Account;
        _connection.Text = status.Connection;
        _connectionWarning.Text = status.ConnectionWarning;
        _connectionWarning.Visibility = status.ConnectionWarning.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _version.Text = status.Version;
        _update.Visibility = status.CanUpdate ? Visibility.Visible : Visibility.Collapsed;
        _options.Text = string.Join('\n', status.Options);
        _uploads.Text = string.Join('\n', status.Uploads);
        _queue.Text = status.Queue;
        _quota.Text = string.Join('\n', status.Quota);
        _captures.Text = string.Join('\n', status.Captures);
        _activity.Text = status.Activity.Count == 0 ? "Nothing yet." : string.Join('\n', status.Activity);
        _startup.IsOn = status.StartWithWindows;
        _onlyWithLauncher.IsOn = status.OnlyWithLauncher;
        _maxCaptures.Value = status.MaxCaptures;
        _maxMegabytes.Value = status.MaxMegabytes;

        // Not while the user types a path.
        if (!_folderFocused)
        {
            _folder.Text = status.CapturesFolder;
        }

        _height.SelectedIndex = status.MaxHeight is { } chosenHeight && CaptureHeight.Choices.ToList().IndexOf(chosenHeight) is >= 0 and var index ? index + 1 : 0;

        (_accountButton.Content, _accountButton.IsEnabled) = status.SignIn switch
        {
            SignInState.SignedIn => ("Disconnect", true),
            SignInState.SigningIn => ("Cancel connecting", true),
            SignInState.SigningOut => ("Disconnecting…", false),
            _ => ("Connect", true),
        };

        if (!_recording && _pending is null)
        {
            _key.PlaceholderText = "No key chosen yet";
            _change.IsEnabled = false;
            SetText(_key, status.Hotkey is { } chord ? HotkeyText.Format(chord) : "");
            _warning.Text = status.Hotkey is { } shown ? HotkeyText.Warning(shown) ?? "" : "";
            _warning.Visibility = _warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        _showing = false;
    }

    // The box listens while it has the focus: click it and press the key. Nothing is applied until Change.
    private void StartRecording()
    {
        _recording = true;
        _client.Send(new WindowCommand(CommandKind.SetRecording, Flag: true));

        if (_pending is null)
        {
            _key.Text = "";
            _key.PlaceholderText = "Press the key you want";
        }
    }

    private void StopRecording()
    {
        if (!_recording)
        {
            return;
        }

        _recording = false;
        _client.Send(new WindowCommand(CommandKind.SetRecording, Flag: false));

        // What was pressed stays in the box, waiting for Change; with nothing pressed, the key in use returns.
        Show(_status);
    }

    private void ApplyPending()
    {
        if (_pending is not { } chord)
        {
            return;
        }

        _client.Send(new WindowCommand(CommandKind.SetHotkey, chord));

        // Shown at once: the tray's own answer follows within a moment.
        _status = _status with { Hotkey = chord };
        _pending = null;
        Show(_status);
    }

    private void ShowPending(HotkeyChord chord)
    {
        _pending = chord;
        _key.Text = HotkeyText.Format(chord);
        _warning.Text = HotkeyText.Warning(chord) ?? "";
        _warning.Visibility = _warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _change.IsEnabled = chord != _status.Hotkey;
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!_recording)
        {
            return;
        }

        // Nothing else may act on the key: not Tab, nor the arrows, nor Enter.
        e.Handled = true;

        // A key held down repeats: only its first press counts.
        if (e.KeyStatus.WasKeyDown)
        {
            return;
        }

        var step = KeyRecording.Step((ushort)e.Key, HeldModifiers());

        switch (step.Outcome)
        {
            case RecordingOutcome.Held:
            case RecordingOutcome.Refused:
                _key.Text = step.Text;
                break;

            case RecordingOutcome.Chosen:
                ShowPending(step.Chord!);
                break;

            case RecordingOutcome.Cancelled:
                // Esc alone: forget the key pressed, and leave the box, which returns the key in use.
                _pending = null;
                _change.IsEnabled = false;
                FocusManager.TryMoveFocus(FocusNavigationDirection.Next);
                StopRecording();
                break;
        }
    }


    private static KeyModifiers HeldModifiers()
    {
        var held = KeyModifiers.None;

        if (IsDown(VirtualKey.Control))
        {
            held |= KeyModifiers.Control;
        }

        if (IsDown(VirtualKey.Menu))
        {
            held |= KeyModifiers.Alt;
        }

        if (IsDown(VirtualKey.Shift))
        {
            held |= KeyModifiers.Shift;
        }

        if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows))
        {
            held |= KeyModifiers.Windows;
        }

        return held;
    }

    private static bool IsDown(VirtualKey key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;

    private static void SetText(TextBox box, string text)
    {
        if (box.Text != text)
        {
            box.Text = text;
        }
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    private const int AnyProcess = -1;

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    // A WinUI window does not take the icon of its program by itself.
    private void SetOwnIcon()
    {
        var icon = LoadIcon(GetModuleHandle(0), ProgramIcon);

        if (icon != 0)
        {
            AppWindow.SetIcon(Microsoft.UI.Win32Interop.GetIconIdFromIcon(icon));
        }
    }

    // The resource id under which the build puts the program's icon.
    private const nint ProgramIcon = 32512;

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "LoadIconW")]
    private static partial nint LoadIcon(nint module, nint name);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    private static partial nint GetModuleHandle(nint name);

    private static TextBlock Text(double top = 0) =>
        new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Margin = new Thickness(0, top, 0, 0) };

    private static TextBlock Heading(string text, bool first = false) => new()
    {
        Text = text,
        Margin = new Thickness(0, first ? 0 : 16, 0, 0),
        Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"],
    };

    private static ScrollViewer Page(params UIElement[] children)
    {
        var panel = new StackPanel { Margin = new Thickness(28), Spacing = 8 };

        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        return new ScrollViewer { Content = panel };
    }

    private static NavigationViewItem Item(string text, string tag, Symbol symbol) =>
        new() { Content = text, Tag = tag, Icon = new SymbolIcon(symbol) };
}
