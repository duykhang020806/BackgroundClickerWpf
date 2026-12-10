using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BackgroundClicker.Wpf.I18n;

namespace BackgroundClicker.Wpf
{

public partial class MainWindow : Window
{
	private enum AppMode
	{
		SingleBackground = 0,
		RecordBackground = 1,
		RecordFullFocus = 2
	}

	private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

	private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

	private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

	private struct KBDLLHOOKSTRUCT
	{
		public uint vkCode;

		public uint scanCode;

		public uint flags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	public struct POINT
	{
		public int X;

		public int Y;
	}

	private sealed class DesktopWindowItem
	{
		public IntPtr Handle { get; set; }

		public string Title { get; set; }

		public string ProcessName { get; set; }
	}

	private const int GWL_EXSTYLE = -20;

	private const int WS_EX_TOOLWINDOW = 0x00000080;

	private const int WS_EX_APPWINDOW = 0x00040000;

	private const int DWMWA_CLOAKED = 14;

	private const uint GA_ROOT = 2u;

	private const uint WM_LBUTTONDOWN = 513u;

	private const uint WM_LBUTTONUP = 514u;

	private const int WH_KEYBOARD_LL = 13;

	private const int WH_MOUSE_LL = 14;

	private const uint WM_KEYDOWN_MSG = 256u;

	private const uint WM_SYSKEYDOWN_MSG = 260u;

	private const uint WM_HOTKEY = 786u;

	private const int HOTKEY_ID_START_STOP = 1;

	private const int HOTKEY_ID_RECORD = 2;

	private const uint VK_F7 = 118u;

	private const uint VK_F8 = 119u;

	private const uint VK_F10 = 121u;

	private const uint VK_ESCAPE = 27u;

	private const int HoldDriftTolerance = 6;

	private readonly LowLevelMouseProc _captureMouseProc;

	private readonly LowLevelKeyboardProc _keyProc;

	private readonly DispatcherTimer _mouseHoldTimer;

	private readonly DispatcherTimer _singleClickTimer;

	private readonly DispatcherTimer _recordUiTimer;

	private readonly BackgroundFocusGuard _focusGuard;

	private readonly MouseMacroRecorder _bgMouseRecorder = new MouseMacroRecorder();

	private readonly MouseMacroRecorder _fullMacroRecorder = new MouseMacroRecorder();

	private MacroProfileManager _profileManager;

	private IntPtr _captureMouseHookId = IntPtr.Zero;

	private IntPtr _keyHookId = IntPtr.Zero;

	private IntPtr _windowHandle = IntPtr.Zero;

	private IntPtr _targetWindowHandle = IntPtr.Zero;

	private bool _isUpdatingProfiles;

	private bool _f7HotkeyRegistered;

	private bool _f8HotkeyRegistered;

	private bool _isUiReady;

	private bool _isLoadingSettings;

	private bool _isCaptureArmed;

	private bool _isHoldTracking;

	private POINT _holdOrigin;

	private bool _isSingleRunning;

	private int _singleRepeatLimit;

	private int _singleRunsCompleted;

	private int _totalClicksCount;

	private string _recordingTargetProfileId;

	private string _renamingProfileId;

	private string _statusKey = "status.idle";

	private object[] _statusArgs;

	private bool _statusIsError;

	private AppMode CurrentMode
	{
		get
		{
			if (RecordBgModeRadio != null && RecordBgModeRadio.IsChecked == true)
			{
				return AppMode.RecordBackground;
			}
			if (RecordFullModeRadio != null && RecordFullModeRadio.IsChecked == true)
			{
				return AppMode.RecordFullFocus;
			}
			return AppMode.SingleBackground;
		}
	}

	private MouseMacroRecorder ActiveRecorder => CurrentMode switch
	{
		AppMode.RecordBackground => _bgMouseRecorder,
		AppMode.RecordFullFocus => _fullMacroRecorder,
		_ => null,
	};

	private bool IsAnyRecorderRecording => _bgMouseRecorder.IsRecording || _fullMacroRecorder.IsRecording;

	private bool IsAnyRecorderPlaying => _bgMouseRecorder.IsPlaying || _fullMacroRecorder.IsPlaying;

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

	[DllImport("user32.dll")]
	private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

	[DllImport("user32.dll")]
	private static extern IntPtr WindowFromPoint(POINT Point);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

	[DllImport("user32.dll")]
	private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

	[DllImport("user32.dll")]
	private static extern bool UnhookWindowsHookEx(IntPtr hhk);

	[DllImport("user32.dll")]
	private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out POINT lpPoint);

	[DllImport("user32.dll")]
	private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

	[DllImport("kernel32.dll")]
	private static extern IntPtr GetModuleHandle(string lpModuleName);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern int GetWindowTextLength(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll")]
	private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern IntPtr GetShellWindow();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

	public MainWindow()
	{
		InitializeComponent();
		_captureMouseProc = CaptureMouseHookCallback;
		_keyProc = KeyboardHookCallback;

		_mouseHoldTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.0)
		};
		_mouseHoldTimer.Tick += MouseHoldTimer_Tick;

		_singleClickTimer = new DispatcherTimer();
		_singleClickTimer.Tick += SingleClickTimer_Tick;

		_focusGuard = new BackgroundFocusGuard(base.Dispatcher, () => _windowHandle);
		_bgMouseRecorder.FocusGuard = _focusGuard;

		_recordUiTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(100)
		};
		_recordUiTimer.Tick += RecordUiTimer_Tick;

		_bgMouseRecorder.PlaybackFinished += Recorder_PlaybackFinished;
		_fullMacroRecorder.PlaybackFinished += Recorder_PlaybackFinished;
		_bgMouseRecorder.ClickDispatched += Recorder_ClickDispatched;
		_fullMacroRecorder.ClickDispatched += Recorder_ClickDispatched;

		base.SourceInitialized += MainWindow_SourceInitialized;
		base.Closed += MainWindow_Closed;

		InitializeLanguagePicker();
		InitializeVersionLabel();
		LoadSettingsIntoUi();
		LoadSavedMacros();
		Loc.LanguageChanged += OnLanguageChanged;
		_isUiReady = true;
		ApplyModeUi();
		ApplyClickCount();
		ApplyStatus();
	}

	private static string GetLegacyMacroSavePath(AppMode mode)
	{
		string dir = Path.GetDirectoryName(AppSettings.GetSettingsFilePath()) ?? AppDomain.CurrentDomain.BaseDirectory;
		string file = mode == AppMode.RecordFullFocus ? "macro_full.xml" : "macro_bg.xml";
		return Path.Combine(dir, file);
	}

	private void LoadSavedMacros()
	{
		string dir = Path.GetDirectoryName(AppSettings.GetSettingsFilePath()) ?? AppDomain.CurrentDomain.BaseDirectory;
		_profileManager = new MacroProfileManager(dir);
		_profileManager.Load(
			GetLegacyMacroSavePath(AppMode.RecordBackground),
			GetLegacyMacroSavePath(AppMode.RecordFullFocus),
			Loc.T("recorder.profileDefault"));
		LoadSelectedProfileIntoRecorder(isFullFocus: false);
		LoadSelectedProfileIntoRecorder(isFullFocus: true);
	}

	private void LoadSelectedProfileIntoRecorder(bool isFullFocus)
	{
		MouseMacroRecorder rec = isFullFocus ? _fullMacroRecorder : _bgMouseRecorder;
		if (rec.IsRecording || rec.IsPlaying)
		{
			return;
		}
		MacroProfileEntry selected = _profileManager?.GetSelectedProfile(isFullFocus);
		string path = _profileManager?.GetProfileFilePath(selected);
		rec.Clear();
		if (!string.IsNullOrEmpty(path) && File.Exists(path))
		{
			rec.LoadFromFile(path);
		}
	}

	private void InitializeVersionLabel()
	{
		Version version = Assembly.GetExecutingAssembly().GetName().Version;
		VersionTextBlock.Text = $"v{version.Major}.{version.Minor}.{version.Build}";
	}

	private void InitializeLanguagePicker()
	{
		LanguageComboBox.ItemsSource = Loc.Available;
		LanguageComboBox.SelectedItem = Loc.Current;
	}

	private void LoadSettingsIntoUi()
	{
		_isLoadingSettings = true;
		try
		{
			AppSettings settings = App.Settings ?? new AppSettings();
			WindowTitleTextBox.Text = settings.WindowTitle ?? string.Empty;
			XCoordTextBox.Text = settings.X.ToString(CultureInfo.InvariantCulture);
			YCoordTextBox.Text = settings.Y.ToString(CultureInfo.InvariantCulture);
			double interval = settings.IntervalSeconds > 0.0 ? settings.IntervalSeconds : 1.0;
			IntervalTextBox.Text = interval.ToString(CultureInfo.InvariantCulture);
			EnableAutoRepeatCheckBox.IsChecked = settings.AutoRepeat;
			RepeatCountTextBox.Text = string.IsNullOrWhiteSpace(settings.RepeatCount) ? "0" : settings.RepeatCount;

			switch ((AppMode)settings.SelectedMode)
			{
			case AppMode.RecordBackground:
				RecordBgModeRadio.IsChecked = true;
				break;
			case AppMode.RecordFullFocus:
				RecordFullModeRadio.IsChecked = true;
				break;
			default:
				SinglePointModeRadio.IsChecked = true;
				break;
			}
		}
		finally
		{
			_isLoadingSettings = false;
		}
	}

	private void SaveSettingsFromUi()
	{
		if (_isLoadingSettings || !_isUiReady || App.Settings == null)
		{
			return;
		}
		int.TryParse(XCoordTextBox.Text, out var x);
		int.TryParse(YCoordTextBox.Text, out var y);
		double.TryParse(IntervalTextBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var interval);
		App.Settings.SelectedMode = (int)CurrentMode;
		App.Settings.WindowTitle = (WindowTitleTextBox.Text ?? string.Empty).Trim();
		App.Settings.X = x;
		App.Settings.Y = y;
		App.Settings.IntervalSeconds = interval > 0.0 ? interval : 1.0;
		App.Settings.AutoRepeat = EnableAutoRepeatCheckBox.IsChecked == true;
		App.Settings.RepeatCount = (RepeatCountTextBox.Text ?? "0").Trim();
		App.Settings.Save();
	}

	private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (LanguageComboBox.SelectedItem is Language language)
		{
			App.ChangeLanguage(language);
		}
	}

	private void OnLanguageChanged(object sender, EventArgs e)
	{
		ApplyStatus();
		ApplyClickCount();
		ApplyCaptureButtonState();
		RefreshRecordUi();
		ApplyExecutionButtonState();
	}

	private void SettingField_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (!_isLoadingSettings && ReferenceEquals(sender, WindowTitleTextBox))
		{
			_targetWindowHandle = IntPtr.Zero;
		}
		SaveSettingsFromUi();
	}

	private void IntervalPreset_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button button && button.Tag != null)
		{
			IntervalTextBox.Text = button.Tag.ToString();
		}
	}

	private void EnableAutoRepeatCheckBox_Changed(object sender, RoutedEventArgs e)
	{
		SaveSettingsFromUi();
		UpdateRepeatCountEnabled();
	}

	private void TargetMode_Changed(object sender, RoutedEventArgs e)
	{
		if (!_isUiReady)
		{
			return;
		}
		SaveSettingsFromUi();
		ApplyModeUi();
	}

	private void ApplyModeUi()
	{
		if (SinglePanel == null || RecordPanel == null)
		{
			return;
		}
		AppMode mode = CurrentMode;
		bool isSingle = mode == AppMode.SingleBackground;
		SinglePanel.Visibility = isSingle ? Visibility.Visible : Visibility.Collapsed;
		RecordPanel.Visibility = isSingle ? Visibility.Collapsed : Visibility.Visible;

		if (!isSingle && _isCaptureArmed)
		{
			DisarmCapture(cancelled: true);
		}
		if (WindowListPopup != null)
		{
			WindowListPopup.IsOpen = false;
		}
		CancelProfileRename();
		if (mode == AppMode.RecordBackground)
		{
			RecordModeHintText.Text = Loc.T("recorder.hintBg");
		}
		else if (mode == AppMode.RecordFullFocus)
		{
			RecordModeHintText.Text = Loc.T("recorder.hintFull");
		}
		ApplyCaptureButtonState();
		RefreshRecordUi();
		UpdateRepeatCountEnabled();
		ApplyExecutionButtonState();
	}

	private void UpdateRepeatCountEnabled()
	{
		if (RepeatCountTextBox == null)
		{
			return;
		}
		bool busy = _isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying;
		RepeatCountTextBox.IsEnabled = !busy && EnableAutoRepeatCheckBox.IsChecked == true;
	}

	private void SetUiEnabledState(bool isEnabled)
	{
		SinglePointModeRadio.IsEnabled = isEnabled;
		RecordBgModeRadio.IsEnabled = isEnabled;
		RecordFullModeRadio.IsEnabled = isEnabled;
		WindowTitleTextBox.IsEnabled = isEnabled;
		WindowListButton.IsEnabled = isEnabled;
		if (!isEnabled && WindowListPopup != null)
		{
			WindowListPopup.IsOpen = false;
		}
		XCoordTextBox.IsEnabled = isEnabled;
		YCoordTextBox.IsEnabled = isEnabled;
		AutoSetupButton.IsEnabled = isEnabled;
		IntervalTextBox.IsEnabled = isEnabled;
		EnableAutoRepeatCheckBox.IsEnabled = isEnabled;
		UpdateRepeatCountEnabled();
		RefreshRecordUi();
	}

	private bool TryParseRepeatCount(out int repeatCount)
	{
		repeatCount = 1;
		if (EnableAutoRepeatCheckBox.IsChecked != true)
		{
			return true;
		}
		string raw = (RepeatCountTextBox.Text ?? string.Empty).Trim();
		if (string.IsNullOrEmpty(raw))
		{
			repeatCount = 0;
			return true;
		}
		if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out repeatCount) || repeatCount < 0)
		{
			UpdateStatus("status.invalidRepeat", true);
			return false;
		}
		return true;
	}

	private void ExecutionButton_Click(object sender, RoutedEventArgs e)
	{
		if (CurrentMode == AppMode.SingleBackground)
		{
			ToggleSingleExecution();
		}
		else
		{
			ToggleRecordPlayback(fromButtonClick: true);
		}
	}

	private void ToggleSingleExecution()
	{
		if (_isSingleRunning)
		{
			StopSingleExecution(stoppedByUser: true);
			return;
		}
		string title = (WindowTitleTextBox.Text ?? string.Empty).Trim();
		if (string.IsNullOrEmpty(title))
		{
			UpdateStatus("status.noTarget", true);
			return;
		}
		if (!int.TryParse(XCoordTextBox.Text, out var x) || !int.TryParse(YCoordTextBox.Text, out var y))
		{
			UpdateStatus("status.invalidCoordinates", true);
			return;
		}
		if (x == 0 && y == 0)
		{
			UpdateStatus("status.zeroCoordinates", true);
			return;
		}
		if (ResolveSingleTargetWindow() == IntPtr.Zero)
		{
			UpdateStatus("status.targetNotFoundTitle", true);
			return;
		}

		if (!TryParseRepeatCount(out var repeatCount))
		{
			return;
		}
		if (EnableAutoRepeatCheckBox.IsChecked == true)
		{
			if (!double.TryParse(IntervalTextBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var intervalSec) || intervalSec <= 0.0)
			{
				UpdateStatus("status.invalidInterval", true);
				return;
			}
			_singleRepeatLimit = repeatCount;
			_singleRunsCompleted = 0;
			if (!SendSingleBackgroundClick(x, y))
			{
				return;
			}
			_singleRunsCompleted = 1;
			if (_singleRepeatLimit > 0 && _singleRunsCompleted >= _singleRepeatLimit)
			{
				UpdateStatus("status.completedCount", false, _singleRunsCompleted);
				return;
			}
			_isSingleRunning = true;
			SetUiEnabledState(isEnabled: false);
			ApplyExecutionButtonState();
			UpdateStatus("status.running", false);
			_singleClickTimer.Interval = TimeSpan.FromMilliseconds(intervalSec * 1000.0);
			_singleClickTimer.Start();
		}
		else
		{
			SendSingleBackgroundClick(x, y);
		}
	}

	private void StopSingleExecution(bool stoppedByUser)
	{
		_singleClickTimer.Stop();
		_focusGuard.Stop();
		_isSingleRunning = false;
		SetUiEnabledState(isEnabled: true);
		ApplyExecutionButtonState();
		if (stoppedByUser)
		{
			UpdateStatus("status.stoppedByUser", false);
		}
	}

	private void SingleClickTimer_Tick(object sender, EventArgs e)
	{
		if (!int.TryParse(XCoordTextBox.Text, out var x) || !int.TryParse(YCoordTextBox.Text, out var y))
		{
			StopSingleExecution(stoppedByUser: false);
			UpdateStatus("status.invalidCoordinates", true);
			return;
		}
		if (!SendSingleBackgroundClick(x, y))
		{
			StopSingleExecution(stoppedByUser: false);
			return;
		}
		_singleRunsCompleted++;
		if (_singleRepeatLimit > 0 && _singleRunsCompleted >= _singleRepeatLimit)
		{
			StopSingleExecution(stoppedByUser: false);
			UpdateStatus("status.completedCount", false, _singleRunsCompleted);
		}
	}

	private IntPtr ResolveSingleTargetWindow()
	{
		if (_targetWindowHandle != IntPtr.Zero && IsWindow(_targetWindowHandle))
		{
			return _targetWindowHandle;
		}
		string title = (WindowTitleTextBox.Text ?? string.Empty).Trim();
		IntPtr hwnd = FindWindowByApproxTitle(title);
		_targetWindowHandle = hwnd;
		return hwnd;
	}

	private bool SendSingleBackgroundClick(int x, int y)
	{
		IntPtr hwnd = ResolveSingleTargetWindow();
		if (hwnd == IntPtr.Zero)
		{
			UpdateStatus("status.targetNotFoundTitle", true);
			return false;
		}
		_focusGuard.BeforeBackgroundAction(hwnd);
		bool sent = MouseMacroRecorder.SendBackgroundLeftClick(hwnd, x, y);
		_focusGuard.AfterBackgroundAction(hwnd, sent);
		if (!sent)
		{
			UpdateStatus("status.targetNotFoundTitle", true);
			return false;
		}
		_totalClicksCount++;
		ApplyClickCount();
		UpdateStatus("status.clickSent", false);
		return true;
	}

	private void RecordButton_Click(object sender, RoutedEventArgs e)
	{
		if (_isSingleRunning || IsAnyRecorderPlaying)
		{
			return;
		}
		MouseMacroRecorder rec = ActiveRecorder;
		if (rec == null)
		{
			return;
		}
		if (rec.IsRecording)
		{
			StopActiveRecording(fromButtonClick: true);
		}
		else
		{
			StartActiveRecording(overwriteSelected: false);
		}
	}

	private void ReRecordButton_Click(object sender, RoutedEventArgs e)
	{
		if (_isSingleRunning || IsAnyRecorderPlaying || IsAnyRecorderRecording)
		{
			return;
		}
		StartActiveRecording(overwriteSelected: true);
	}

	private void ToggleRecordPlayback(bool fromButtonClick)
	{
		MouseMacroRecorder rec = ActiveRecorder;
		if (rec == null)
		{
			return;
		}
		if (rec.IsPlaying)
		{
			rec.StopPlayback();
			UpdateStatus("status.stoppedByUser", false);
			return;
		}
		if (rec.IsRecording)
		{
			StopActiveRecording(fromButtonClick);
		}
		StartActivePlayback();
	}

	private void StartActiveRecording(bool overwriteSelected)
	{
		if (_isSingleRunning || _isCaptureArmed || IsAnyRecorderPlaying || IsAnyRecorderRecording)
		{
			return;
		}
		if (CurrentMode == AppMode.SingleBackground)
		{
			RecordBgModeRadio.IsChecked = true;
		}
		CommitOrCancelProfileRename();
		MouseMacroRecorder rec = ActiveRecorder;
		if (rec == null)
		{
			return;
		}
		bool recordKeyboard = CurrentMode == AppMode.RecordFullFocus;
		_recordingTargetProfileId = overwriteSelected
			? _profileManager?.GetSelectedProfile(recordKeyboard)?.Id
			: null;
		if (!rec.StartRecording(_windowHandle, recordKeyboard))
		{
			_recordingTargetProfileId = null;
			UpdateStatus("recorder.status.hookError", true);
			RefreshRecordUi();
			return;
		}
		_recordUiTimer.Start();
		UpdateKeyboardHookState();
		SetUiEnabledState(isEnabled: false);
		UpdateStatus(recordKeyboard ? "recorder.status.recordingFull" : "recorder.status.recordingBg", false);
		RefreshRecordUi();
		ApplyExecutionButtonState();
	}

	private void StopActiveRecording(bool fromButtonClick)
	{
		MouseMacroRecorder rec = _bgMouseRecorder.IsRecording
			? _bgMouseRecorder
			: (_fullMacroRecorder.IsRecording ? _fullMacroRecorder : null);
		if (rec == null)
		{
			return;
		}
		_recordUiTimer.Stop();
		IntPtr excludeHandle = fromButtonClick ? _windowHandle : IntPtr.Zero;
		rec.StopRecording(excludeHandle);
		bool isFullFocus = rec == _fullMacroRecorder;
		string targetId = _recordingTargetProfileId;
		_recordingTargetProfileId = null;

		if (rec.HasRecording && _profileManager != null)
		{
			double durationSec = rec.RecordedDuration.TotalSeconds;
			MacroProfileEntry entry = null;
			if (!string.IsNullOrEmpty(targetId) && _profileManager.SelectProfile(isFullFocus, targetId))
			{
				entry = _profileManager.GetSelectedProfile(isFullFocus);
			}
			if (entry == null)
			{
				entry = _profileManager.CreateProfile(isFullFocus, Loc.T("recorder.profileDefault"));
			}
			string path = _profileManager.GetProfileFilePath(entry);
			if (!string.IsNullOrEmpty(path))
			{
				rec.SaveToFile(path);
			}
			_profileManager.UpdateProfileDuration(isFullFocus, entry.Id, durationSec);
		}
		else
		{
			LoadSelectedProfileIntoRecorder(isFullFocus);
		}
		UpdateKeyboardHookState();
		SetUiEnabledState(isEnabled: true);
		if (rec.HasRecording)
		{
			string sec = rec.RecordedDuration.TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture);
			UpdateStatus("recorder.status.recorded", false, sec);
		}
		else
		{
			UpdateStatus("recorder.status.empty", true);
		}
		RefreshRecordUi();
		ApplyExecutionButtonState();
	}

	private void StartActivePlayback()
	{
		CommitOrCancelProfileRename();
		MouseMacroRecorder rec = ActiveRecorder;
		if (rec == null || !rec.HasRecording)
		{
			UpdateStatus("recorder.status.noRecording", true);
			RefreshRecordUi();
			return;
		}
		if (!TryParseRepeatCount(out var repeatCount))
		{
			return;
		}
		bool blockingMode = CurrentMode == AppMode.RecordFullFocus;
		if (rec.StartPlayback(repeatCount, blockingMode))
		{
			UpdateKeyboardHookState();
			SetUiEnabledState(isEnabled: false);
			UpdateStatus(blockingMode ? "recorder.status.playingFull" : "recorder.status.playingBg", false);
			RefreshRecordUi();
			ApplyExecutionButtonState();
		}
	}

	private void Recorder_PlaybackFinished(bool completedNormally)
	{
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			UpdateKeyboardHookState();
			SetUiEnabledState(isEnabled: true);
			if (completedNormally)
			{
				UpdateStatus("recorder.status.completed", false);
			}
			else if (_statusKey == "recorder.status.playingBg" || _statusKey == "recorder.status.playingFull")
			{
				UpdateStatus("status.stoppedByUser", false);
			}
			RefreshRecordUi();
			ApplyExecutionButtonState();
		});
	}

	private void RecordUiTimer_Tick(object sender, EventArgs e)
	{
		if (IsAnyRecorderRecording)
		{
			UpdateRecordingButtonText();
		}
	}

	private void RefreshRecordUi()
	{
		if (RecordButton == null)
		{
			return;
		}
		MouseMacroRecorder rec = ActiveRecorder;
		bool isRecording = rec != null && rec.IsRecording;
		bool isPlaying = rec != null && rec.IsPlaying;

		RecordButton.IsEnabled = rec != null && !isPlaying && !_isSingleRunning;
		UpdateRecordingButtonText();
		RecordButton.Style = (Style)FindResource(isRecording ? "StopButton" : "SecondaryButton");
		RefreshProfileUi();
	}

	private void UpdateRecordingButtonText()
	{
		if (RecordButton == null)
		{
			return;
		}
		MouseMacroRecorder rec = ActiveRecorder;
		if (rec != null && rec.IsRecording)
		{
			string elapsed = rec.RecordingElapsed.ToString(@"mm\:ss\.f", CultureInfo.InvariantCulture);
			RecordButton.Content = Loc.T("recorder.button.stopRecordElapsed", elapsed);
		}
		else
		{
			RecordButton.Content = Loc.T("recorder.button.record");
		}
	}

	private void RefreshProfileUi()
	{
		if (RecordListBox == null || _profileManager == null)
		{
			return;
		}
		AppMode mode = CurrentMode;
		if (mode == AppMode.SingleBackground)
		{
			return;
		}
		bool isFullFocus = mode == AppMode.RecordFullFocus;
		bool busy = _isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying;
		IReadOnlyList<MacroProfileEntry> profiles = _profileManager.GetProfiles(isFullFocus);
		MacroProfileEntry selected = _profileManager.GetSelectedProfile(isFullFocus);

		_isUpdatingProfiles = true;
		try
		{
			RecordListBox.ItemsSource = null;
			RecordListBox.ItemsSource = profiles;
			RecordListBox.SelectedValue = selected?.Id;
		}
		finally
		{
			_isUpdatingProfiles = false;
		}

		if (EmptyRecordListText != null)
		{
			EmptyRecordListText.Visibility = profiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
		}
		RecordListBox.IsEnabled = !busy;
		if (ReRecordButton != null)
		{
			ReRecordButton.IsEnabled = !busy && selected != null;
		}
		if (busy)
		{
			CancelProfileRename();
		}
	}

	private void RecordListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_isUpdatingProfiles || !_isUiReady || _profileManager == null)
		{
			return;
		}
		AppMode mode = CurrentMode;
		if (mode == AppMode.SingleBackground || _isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying)
		{
			return;
		}
		if (RecordListBox.SelectedItem is MacroProfileEntry entry)
		{
			bool isFullFocus = mode == AppMode.RecordFullFocus;
			_profileManager.SelectProfile(isFullFocus, entry.Id);
			LoadSelectedProfileIntoRecorder(isFullFocus);
			if (ReRecordButton != null)
			{
				ReRecordButton.IsEnabled = true;
			}
			ApplyExecutionButtonState();
		}
	}

	private void RecordListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (_profileManager == null || _isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying)
		{
			return;
		}
		if (e.OriginalSource is DependencyObject dep)
		{
			for (DependencyObject cur = dep; cur != null && cur != RecordListBox; cur = VisualTreeHelper.GetParent(cur))
			{
				if (cur is Button)
				{
					return;
				}
			}
		}
		if (RecordListBox.SelectedItem is MacroProfileEntry entry)
		{
			BeginProfileRename(entry.Id, entry.Name);
		}
	}

	private void RowRenameButton_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (_profileManager == null || _isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying)
		{
			return;
		}
		AppMode mode = CurrentMode;
		if (mode == AppMode.SingleBackground)
		{
			return;
		}
		string id = (sender as Button)?.Tag as string;
		bool isFullFocus = mode == AppMode.RecordFullFocus;
		MacroProfileEntry target = FindProfileById(isFullFocus, id) ?? _profileManager.GetSelectedProfile(isFullFocus);
		if (target != null)
		{
			_profileManager.SelectProfile(isFullFocus, target.Id);
			LoadSelectedProfileIntoRecorder(isFullFocus);
			RefreshProfileUi();
			BeginProfileRename(target.Id, target.Name);
		}
	}

	private void RowDeleteButton_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (_profileManager == null || _isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying)
		{
			return;
		}
		AppMode mode = CurrentMode;
		if (mode == AppMode.SingleBackground)
		{
			return;
		}
		CancelProfileRename();
		string id = (sender as Button)?.Tag as string;
		bool isFullFocus = mode == AppMode.RecordFullFocus;
		MacroProfileEntry target = FindProfileById(isFullFocus, id) ?? _profileManager.GetSelectedProfile(isFullFocus);
		if (target == null)
		{
			return;
		}
		_profileManager.DeleteProfile(isFullFocus, target.Id, out string deletedName);
		LoadSelectedProfileIntoRecorder(isFullFocus);
		RefreshRecordUi();
		ApplyExecutionButtonState();
		if (!string.IsNullOrEmpty(deletedName))
		{
			UpdateStatus("recorder.status.profileDeleted", false, deletedName);
		}
	}

	private MacroProfileEntry FindProfileById(bool isFullFocus, string id)
	{
		if (_profileManager == null || string.IsNullOrEmpty(id))
		{
			return null;
		}
		IReadOnlyList<MacroProfileEntry> profiles = _profileManager.GetProfiles(isFullFocus);
		for (int i = 0; i < profiles.Count; i++)
		{
			if (string.Equals(profiles[i].Id, id, StringComparison.Ordinal))
			{
				return profiles[i];
			}
		}
		return null;
	}

	private void SaveProfileNameButton_Click(object sender, RoutedEventArgs e)
	{
		CommitProfileRename(keepOpenOnEmpty: true);
	}

	private void CancelProfileNameButton_Click(object sender, RoutedEventArgs e)
	{
		CancelProfileRename();
	}

	private void ProfileRenameTextBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Enter)
		{
			e.Handled = true;
			CommitProfileRename(keepOpenOnEmpty: true);
		}
		else if (e.Key == Key.Escape)
		{
			e.Handled = true;
			CancelProfileRename();
		}
	}

	private void BeginProfileRename(string profileId, string currentName)
	{
		if (ProfileRenameGrid == null || ProfileRenameTextBox == null)
		{
			return;
		}
		_renamingProfileId = profileId;
		ProfileRenameGrid.Visibility = Visibility.Visible;
		ProfileRenameTextBox.Text = currentName ?? string.Empty;
		ProfileRenameTextBox.Focus();
		ProfileRenameTextBox.SelectAll();
	}

	private void CancelProfileRename()
	{
		_renamingProfileId = null;
		if (ProfileRenameGrid != null)
		{
			ProfileRenameGrid.Visibility = Visibility.Collapsed;
		}
	}

	private void CommitOrCancelProfileRename()
	{
		if (ProfileRenameGrid != null && ProfileRenameGrid.Visibility == Visibility.Visible)
		{
			CommitProfileRename(keepOpenOnEmpty: false);
		}
	}

	private void CommitProfileRename(bool keepOpenOnEmpty)
	{
		if (_profileManager == null || ProfileRenameGrid == null || ProfileRenameGrid.Visibility != Visibility.Visible)
		{
			return;
		}
		AppMode mode = CurrentMode;
		if (mode == AppMode.SingleBackground)
		{
			CancelProfileRename();
			return;
		}
		string newName = (ProfileRenameTextBox.Text ?? string.Empty).Trim();
		if (string.IsNullOrEmpty(newName))
		{
			if (keepOpenOnEmpty)
			{
				UpdateStatus("recorder.status.profileNameEmpty", true);
				ProfileRenameTextBox.Focus();
			}
			else
			{
				CancelProfileRename();
			}
			return;
		}
		bool isFullFocus = mode == AppMode.RecordFullFocus;
		string targetId = !string.IsNullOrEmpty(_renamingProfileId)
			? _renamingProfileId
			: _profileManager.GetSelectedProfile(isFullFocus)?.Id;
		if (!string.IsNullOrEmpty(targetId) && _profileManager.RenameProfile(isFullFocus, targetId, newName))
		{
			CancelProfileRename();
			RefreshProfileUi();
			UpdateStatus("recorder.status.profileRenamed", false, newName);
		}
		else
		{
			CancelProfileRename();
		}
	}

	private void ApplyExecutionButtonState()
	{
		if (ExecutionButton == null)
		{
			return;
		}
		bool isSingle = CurrentMode == AppMode.SingleBackground;
		bool isRunning = isSingle ? _isSingleRunning : IsAnyRecorderPlaying;
		ExecutionButton.IsEnabled = isSingle ? !_isCaptureArmed : !IsAnyRecorderRecording;
		ExecutionButton.Content = Loc.T(isRunning ? "playback.stop" : "playback.start");
		ExecutionButton.Style = (Style)FindResource(isRunning ? "StopButton" : "PrimaryButton");
		ApplyStatus();
	}

	private void AutoSetupButton_Click(object sender, RoutedEventArgs e)
	{
		if (_isCaptureArmed)
		{
			DisarmCapture(cancelled: true);
		}
		else
		{
			ArmCapture();
		}
	}

	private void ArmCapture()
	{
		if (_isCaptureArmed || _isSingleRunning)
		{
			return;
		}
		if (WindowListPopup != null)
		{
			WindowListPopup.IsOpen = false;
		}
		_isCaptureArmed = true;
		_isHoldTracking = false;
		if (_captureMouseHookId != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_captureMouseHookId);
		}
		using (Process process = Process.GetCurrentProcess())
		using (ProcessModule module = process.MainModule)
		{
			IntPtr hMod = module != null ? GetModuleHandle(module.ModuleName) : IntPtr.Zero;
			_captureMouseHookId = SetWindowsHookEx(WH_MOUSE_LL, _captureMouseProc, hMod, 0u);
		}
		UpdateKeyboardHookState();
		ApplyCaptureButtonState();
		ApplyExecutionButtonState();
		UpdateStatus("status.captureArmed", false);
	}

	private void DisarmCapture(bool cancelled)
	{
		if (!_isCaptureArmed)
		{
			return;
		}
		_isCaptureArmed = false;
		_isHoldTracking = false;
		_mouseHoldTimer.Stop();
		if (_captureMouseHookId != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_captureMouseHookId);
			_captureMouseHookId = IntPtr.Zero;
		}
		UpdateKeyboardHookState();
		ApplyCaptureButtonState();
		ApplyExecutionButtonState();
		if (cancelled)
		{
			UpdateStatus("status.captureCancelled", false);
		}
	}

	private void ApplyCaptureButtonState()
	{
		if (AutoSetupButton == null)
		{
			return;
		}
		AutoSetupButton.Content = Loc.T(_isCaptureArmed ? "single.cancelPick" : "single.pickPoint");
		AutoSetupButton.Style = (Style)FindResource(_isCaptureArmed ? "StopButton" : "SecondaryButton");
	}

	private IntPtr CaptureMouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
	{
		if (nCode >= 0 && _isCaptureArmed)
		{
			int msg = wParam.ToInt32();
			if (msg == WM_LBUTTONDOWN)
			{
				if (GetCursorPos(out _holdOrigin))
				{
					_isHoldTracking = true;
					_mouseHoldTimer.Start();
				}
			}
			else if (msg == WM_LBUTTONUP)
			{
				_isHoldTracking = false;
				_mouseHoldTimer.Stop();
			}
		}
		return CallNextHookEx(_captureMouseHookId, nCode, wParam, lParam);
	}

	private void MouseHoldTimer_Tick(object sender, EventArgs e)
	{
		_mouseHoldTimer.Stop();
		if (_isCaptureArmed && _isHoldTracking)
		{
			if (GetCursorPos(out var pt) && (Math.Abs(pt.X - _holdOrigin.X) > HoldDriftTolerance || Math.Abs(pt.Y - _holdOrigin.Y) > HoldDriftTolerance))
			{
				_isHoldTracking = false;
				return;
			}
			_isHoldTracking = false;
			CaptureAtCursor();
		}
	}

	private void CaptureAtCursor()
	{
		if (!GetCursorPos(out var pt))
		{
			return;
		}
		IntPtr hwnd = WindowFromPoint(pt);
		if (hwnd != IntPtr.Zero)
		{
			hwnd = GetAncestor(hwnd, GA_ROOT);
		}
		if (hwnd == IntPtr.Zero || hwnd == _windowHandle)
		{
			UpdateStatus("status.noWindowDetected", true);
			return;
		}
		_targetWindowHandle = hwnd;
		ScreenToClient(hwnd, ref pt);

		_isLoadingSettings = true;
		WindowTitleTextBox.Text = GetWindowTitle(hwnd);
		XCoordTextBox.Text = pt.X.ToString(CultureInfo.InvariantCulture);
		YCoordTextBox.Text = pt.Y.ToString(CultureInfo.InvariantCulture);
		_isLoadingSettings = false;
		SaveSettingsFromUi();

		UpdateStatus("status.targetCaptured", false);
		DisarmCapture(cancelled: false);
	}

	private void WindowListButton_Click(object sender, RoutedEventArgs e)
	{
		if (_isSingleRunning || IsAnyRecorderRecording || IsAnyRecorderPlaying || WindowListPopup == null)
		{
			return;
		}
		if (WindowListPopup.IsOpen)
		{
			WindowListPopup.IsOpen = false;
			return;
		}
		List<DesktopWindowItem> windows = EnumerateDesktopWindows();
		if (windows.Count == 0)
		{
			UpdateStatus("single.noDesktopApps", true);
			return;
		}
		DesktopWindowsListBox.ItemsSource = windows;
		DesktopWindowsListBox.SelectedIndex = -1;
		WindowListPopup.IsOpen = true;
		DesktopWindowsListBox.Focus();
	}

	private void DesktopWindowsListBox_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (DesktopWindowsListBox.SelectedItem is DesktopWindowItem item)
		{
			ApplySelectedDesktopWindow(item);
		}
	}

	private void DesktopWindowsListBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Enter && DesktopWindowsListBox.SelectedItem is DesktopWindowItem item)
		{
			e.Handled = true;
			ApplySelectedDesktopWindow(item);
		}
		else if (e.Key == Key.Escape)
		{
			e.Handled = true;
			WindowListPopup.IsOpen = false;
		}
	}

	private void ApplySelectedDesktopWindow(DesktopWindowItem item)
	{
		if (item == null || item.Handle == IntPtr.Zero || !IsWindow(item.Handle))
		{
			WindowListPopup.IsOpen = false;
			return;
		}
		_targetWindowHandle = item.Handle;
		_isLoadingSettings = true;
		WindowTitleTextBox.Text = item.Title;
		_isLoadingSettings = false;
		SaveSettingsFromUi();
		WindowListPopup.IsOpen = false;
		UpdateStatus("status.windowSelected", false, item.Title);
	}

	private List<DesktopWindowItem> EnumerateDesktopWindows()
	{
		List<DesktopWindowItem> items = new List<DesktopWindowItem>();
		IntPtr shellWindow = GetShellWindow();
		try
		{
			EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
			{
				if (hWnd == IntPtr.Zero || hWnd == _windowHandle || hWnd == shellWindow)
				{
					return true;
				}
				if (!IsWindow(hWnd) || !IsWindowVisible(hWnd))
				{
					return true;
				}
				int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
				if ((exStyle & WS_EX_TOOLWINDOW) != 0 && (exStyle & WS_EX_APPWINDOW) == 0)
				{
					return true;
				}
				try
				{
					if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
					{
						return true;
					}
				}
				catch
				{
				}
				string title = GetWindowTitle(hWnd);
				if (string.IsNullOrWhiteSpace(title))
				{
					return true;
				}
				string procName = string.Empty;
				try
				{
					GetWindowThreadProcessId(hWnd, out uint pid);
					if (pid != 0)
					{
						using Process proc = Process.GetProcessById((int)pid);
						procName = proc.ProcessName;
					}
				}
				catch
				{
				}
				items.Add(new DesktopWindowItem
				{
					Handle = hWnd,
					Title = title,
					ProcessName = procName
				});
				return true;
			}, IntPtr.Zero);
		}
		catch
		{
		}
		return items;
	}

	private static string GetWindowTitle(IntPtr hWnd)
	{
		if (hWnd == IntPtr.Zero || !IsWindow(hWnd))
		{
			return string.Empty;
		}
		int len = GetWindowTextLength(hWnd);
		if (len <= 0)
		{
			return string.Empty;
		}
		StringBuilder sb = new StringBuilder(len + 1);
		GetWindowText(hWnd, sb, sb.Capacity);
		return sb.ToString();
	}

	private IntPtr FindWindowByApproxTitle(string savedTitle)
	{
		if (string.IsNullOrWhiteSpace(savedTitle))
		{
			return IntPtr.Zero;
		}
		string target = savedTitle.Trim();
		IntPtr exact = FindWindow(null, target);
		if (exact != IntPtr.Zero && IsWindow(exact) && IsWindowVisible(exact))
		{
			return exact;
		}
		IntPtr found = IntPtr.Zero;
		try
		{
			EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
			{
				if (!IsWindow(hWnd) || !IsWindowVisible(hWnd))
				{
					return true;
				}
				string title = GetWindowTitle(hWnd);
				if (!string.IsNullOrWhiteSpace(title) && (title.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0))
				{
					found = hWnd;
					return false;
				}
				return true;
			}, IntPtr.Zero);
		}
		catch
		{
			found = IntPtr.Zero;
		}
		return found;
	}

	private void MainWindow_SourceInitialized(object sender, EventArgs e)
	{
		WindowInteropHelper helper = new WindowInteropHelper(this);
		_windowHandle = helper.Handle;
		HwndSource.FromHwnd(_windowHandle)?.AddHook(HwndHook);
		_f8HotkeyRegistered = RegisterHotKey(_windowHandle, HOTKEY_ID_START_STOP, 0u, VK_F8);
		_f7HotkeyRegistered = RegisterHotKey(_windowHandle, HOTKEY_ID_RECORD, 0u, VK_F7);
		UpdateKeyboardHookState();
	}

	private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
	{
		if (msg == WM_HOTKEY)
		{
			int id = wParam.ToInt32();
			if (id == HOTKEY_ID_START_STOP)
			{
				HandleF8Hotkey();
				handled = true;
			}
			else if (id == HOTKEY_ID_RECORD)
			{
				HandleF7Hotkey();
				handled = true;
			}
		}
		return IntPtr.Zero;
	}

	private void UpdateKeyboardHookState()
	{
		bool needHook = !_f7HotkeyRegistered || !_f8HotkeyRegistered || _isCaptureArmed || IsAnyRecorderRecording || IsAnyRecorderPlaying;
		if (needHook)
		{
			if (_keyHookId == IntPtr.Zero)
			{
				using Process process = Process.GetCurrentProcess();
				using ProcessModule module = process.MainModule;
				IntPtr hMod = module != null ? GetModuleHandle(module.ModuleName) : IntPtr.Zero;
				_keyHookId = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, hMod, 0u);
			}
		}
		else if (_keyHookId != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_keyHookId);
			_keyHookId = IntPtr.Zero;
		}
	}

	private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
	{
		if (nCode >= 0)
		{
			uint msg = (uint)wParam.ToInt32();
			if (msg == WM_KEYDOWN_MSG || msg == WM_SYSKEYDOWN_MSG)
			{
				KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
				if (_isCaptureArmed)
				{
					if (info.vkCode == VK_F10)
					{
						base.Dispatcher.BeginInvoke((Action)CaptureAtCursor);
						return (IntPtr)1;
					}
					if (info.vkCode == VK_ESCAPE)
					{
						base.Dispatcher.BeginInvoke((Action)delegate { DisarmCapture(cancelled: true); });
						return (IntPtr)1;
					}
				}
				if (info.vkCode == VK_F7 && !_f7HotkeyRegistered)
				{
					base.Dispatcher.BeginInvoke((Action)HandleF7Hotkey);
					return (IntPtr)1;
				}
				if (info.vkCode == VK_F8 && !_f8HotkeyRegistered)
				{
					base.Dispatcher.BeginInvoke((Action)HandleF8Hotkey);
					return (IntPtr)1;
				}
				if (info.vkCode == VK_ESCAPE && (IsAnyRecorderRecording || IsAnyRecorderPlaying))
				{
					base.Dispatcher.BeginInvoke((Action)HandleEscapeStop);
					return (IntPtr)1;
				}
			}
		}
		return CallNextHookEx(_keyHookId, nCode, wParam, lParam);
	}

	private void HandleF7Hotkey()
	{
		if (_isSingleRunning || _isCaptureArmed || IsAnyRecorderPlaying)
		{
			return;
		}
		if (IsAnyRecorderRecording)
		{
			StopActiveRecording(fromButtonClick: false);
		}
		else
		{
			StartActiveRecording(overwriteSelected: false);
		}
	}

	private void HandleF8Hotkey()
	{
		if (_isCaptureArmed)
		{
			return;
		}
		if (CurrentMode == AppMode.SingleBackground && !IsAnyRecorderRecording && !IsAnyRecorderPlaying)
		{
			ToggleSingleExecution();
		}
		else
		{
			ToggleRecordPlayback(fromButtonClick: false);
		}
	}

	private void HandleEscapeStop()
	{
		if (IsAnyRecorderRecording)
		{
			StopActiveRecording(fromButtonClick: false);
		}
		else if (_bgMouseRecorder.IsPlaying)
		{
			_bgMouseRecorder.StopPlayback();
			UpdateStatus("status.stoppedByUser", false);
		}
		else if (_fullMacroRecorder.IsPlaying)
		{
			_fullMacroRecorder.StopPlayback();
			UpdateStatus("status.stoppedByUser", false);
		}
	}

	private void ClickCountButton_Click(object sender, RoutedEventArgs e)
	{
		_totalClicksCount = 0;
		ApplyClickCount();
		UpdateStatus("status.clickCountReset", false);
	}

	private void Recorder_ClickDispatched()
	{
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			_totalClicksCount++;
			ApplyClickCount();
		});
	}

	private void ApplyClickCount()
	{
		if (ClickCountButton != null)
		{
			ClickCountButton.Content = Loc.T("status.clickCount", _totalClicksCount);
		}
	}

	private void UpdateStatus(string key, bool isError, params object[] args)
	{
		_statusKey = key;
		_statusArgs = args;
		_statusIsError = isError;
		ApplyStatus();
	}

	private void ApplyStatus()
	{
		if (StatusTextBlock == null || StatusDot == null)
		{
			return;
		}
		StatusTextBlock.Text = Loc.T(_statusKey, _statusArgs);
		string textKey = _statusIsError ? "StateErrorBrush" : "TextDimBrush";
		string dotKey = _statusIsError
			? "StateErrorBrush"
			: (IsAnyRecorderRecording
				? "StateErrorBrush"
				: ((_isSingleRunning || IsAnyRecorderPlaying) ? "StateRunningBrush" : "StateIdleBrush"));
		StatusTextBlock.Foreground = (Brush)FindResource(textKey);
		StatusDot.Fill = (Brush)FindResource(dotKey);
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ButtonState == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}

	private void MinimizeButton_Click(object sender, RoutedEventArgs e)
	{
		base.WindowState = WindowState.Minimized;
	}

	private void CloseButton_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void MainWindow_Closed(object sender, EventArgs e)
	{
		if (IsAnyRecorderRecording)
		{
			StopActiveRecording(fromButtonClick: true);
		}
		_profileManager?.Save();
		_recordUiTimer.Stop();
		_singleClickTimer.Stop();
		_focusGuard.Dispose();
		_mouseHoldTimer.Stop();
		_bgMouseRecorder.PlaybackFinished -= Recorder_PlaybackFinished;
		_fullMacroRecorder.PlaybackFinished -= Recorder_PlaybackFinished;
		_bgMouseRecorder.ClickDispatched -= Recorder_ClickDispatched;
		_fullMacroRecorder.ClickDispatched -= Recorder_ClickDispatched;
		_bgMouseRecorder.Dispose();
		_fullMacroRecorder.Dispose();
		if (_captureMouseHookId != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_captureMouseHookId);
		}
		if (_keyHookId != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_keyHookId);
		}
		if (_windowHandle != IntPtr.Zero)
		{
			if (_f8HotkeyRegistered) UnregisterHotKey(_windowHandle, HOTKEY_ID_START_STOP);
			if (_f7HotkeyRegistered) UnregisterHotKey(_windowHandle, HOTKEY_ID_RECORD);
		}
		Loc.LanguageChanged -= OnLanguageChanged;
		if (Application.Current != null)
		{
			Application.Current.Shutdown();
		}
	}
}
}
