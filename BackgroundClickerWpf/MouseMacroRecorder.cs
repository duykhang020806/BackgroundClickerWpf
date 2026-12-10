using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace BackgroundClicker.Wpf
{

public enum MouseActionKind
{
	Move,
	LeftDown,
	LeftUp,
	RightDown,
	RightUp,
	MiddleDown,
	MiddleUp,
	Wheel,
	HorizontalWheel,
	XButtonDown,
	XButtonUp,
	KeyDown,
	KeyUp
}

public struct RecordedMouseEvent
{
	public long OffsetTicks;

	public MouseActionKind Kind;

	public int ScreenX;

	public int ScreenY;

	public IntPtr RootHwnd;

	public IntPtr TargetChildHwnd;

	public int ClientX;

	public int ClientY;

	public string WindowTitle;

	public uint MouseData;

	public uint VkCode;

	public uint ScanCode;

	public bool IsExtendedKey;

	public bool IsSysKey;
}

public sealed class MouseMacroRecorder : IDisposable
{
	private delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);

	private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

	[StructLayout(LayoutKind.Sequential)]
	private struct POINT
	{
		public int X;

		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct GUITHREADINFO
	{
		public int cbSize;

		public int flags;

		public IntPtr hwndActive;

		public IntPtr hwndFocus;

		public IntPtr hwndCapture;

		public IntPtr hwndMenuOwner;

		public IntPtr hwndMoveSize;

		public IntPtr hwndCaret;

		public RECT rcCaret;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MSLLHOOKSTRUCT
	{
		public POINT pt;

		public uint mouseData;

		public uint flags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct KBDLLHOOKSTRUCT
	{
		public uint vkCode;

		public uint scanCode;

		public uint flags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct INPUT
	{
		public uint type;

		public INPUTUNION u;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct INPUTUNION
	{
		[FieldOffset(0)]
		public MOUSEINPUT mi;

		[FieldOffset(0)]
		public KEYBDINPUT ki;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public uint mouseData;

		public uint dwFlags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public IntPtr dwExtraInfo;
	}

	private const int WH_KEYBOARD_LL = 13;

	private const int WH_MOUSE_LL = 14;

	private const uint GA_ROOT = 2u;

	private const uint CWP_SKIPINVISIBLE = 0x0001u;

	private const uint CWP_SKIPDISABLED = 0x0002u;

	private const int WM_KEYDOWN = 0x0100;

	private const int WM_KEYUP = 0x0101;

	private const int WM_SYSKEYDOWN = 0x0104;

	private const int WM_SYSKEYUP = 0x0105;

	private const int WM_MOUSEMOVE = 0x0200;

	private const int WM_LBUTTONDOWN = 0x0201;

	private const int WM_LBUTTONUP = 0x0202;

	private const int WM_RBUTTONDOWN = 0x0204;

	private const int WM_RBUTTONUP = 0x0205;

	private const int WM_MBUTTONDOWN = 0x0207;

	private const int WM_MBUTTONUP = 0x0208;

	private const int WM_MOUSEWHEEL = 0x020A;

	private const int WM_XBUTTONDOWN = 0x020B;

	private const int WM_XBUTTONUP = 0x020C;

	private const int WM_MOUSEHWHEEL = 0x020E;

	private const uint MK_LBUTTON = 0x0001u;

	private const uint MK_RBUTTON = 0x0002u;

	private const uint MK_MBUTTON = 0x0010u;

	private const uint MK_XBUTTON1 = 0x0020u;

	private const uint MK_XBUTTON2 = 0x0040u;

	private const uint LLMHF_INJECTED = 0x00000001u;

	private const uint LLKHF_EXTENDED = 0x00000001u;

	private const uint LLKHF_INJECTED = 0x00000010u;

	private const uint VK_ESCAPE = 0x1Bu;

	private const uint VK_F7 = 0x76u;

	private const uint VK_F8 = 0x77u;

	private const uint INPUT_MOUSE = 0u;

	private const uint INPUT_KEYBOARD = 1u;

	private const uint MOUSEEVENTF_MOVE = 0x0001u;

	private const uint MOUSEEVENTF_LEFTDOWN = 0x0002u;

	private const uint MOUSEEVENTF_LEFTUP = 0x0004u;

	private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008u;

	private const uint MOUSEEVENTF_RIGHTUP = 0x0010u;

	private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020u;

	private const uint MOUSEEVENTF_MIDDLEUP = 0x0040u;

	private const uint MOUSEEVENTF_XDOWN = 0x0080u;

	private const uint MOUSEEVENTF_XUP = 0x0100u;

	private const uint MOUSEEVENTF_WHEEL = 0x0800u;

	private const uint MOUSEEVENTF_HWHEEL = 0x1000u;

	private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000u;

	private const uint MOUSEEVENTF_ABSOLUTE = 0x8000u;

	private const uint KEYEVENTF_EXTENDEDKEY = 0x0001u;

	private const uint KEYEVENTF_KEYUP = 0x0002u;

	private const int SM_XVIRTUALSCREEN = 76;

	private const int SM_YVIRTUALSCREEN = 77;

	private const int SM_CXVIRTUALSCREEN = 78;

	private const int SM_CYVIRTUALSCREEN = 79;

	private static readonly IntPtr MacroExtraInfo = new IntPtr(0x42434D52);

	private readonly object _recordLock = new object();

	private readonly LowLevelHookProc _mouseProc;

	private readonly LowLevelHookProc _keyProc;

	private readonly Stopwatch _recordStopwatch = new Stopwatch();

	private List<RecordedMouseEvent> _events = new List<RecordedMouseEvent>();

	private long _totalDurationTicks;

	private IntPtr _mouseHookHandle = IntPtr.Zero;

	private IntPtr _keyHookHandle = IntPtr.Zero;

	private IntPtr _ignoreWindowHandle = IntPtr.Zero;

	private CancellationTokenSource _playbackCts;

	private volatile bool _isRecording;

	private volatile bool _isPlaying;

	private bool _recLeftDown;

	private bool _recRightDown;

	private bool _recMiddleDown;

	private bool _recX1Down;

	private bool _recX2Down;

	private readonly Dictionary<uint, RecordedMouseEvent> _recDownKeys = new Dictionary<uint, RecordedMouseEvent>();

	public bool IsRecording => _isRecording;

	public bool IsPlaying => _isPlaying;

	public bool HasRecording
	{
		get
		{
			lock (_recordLock)
			{
				return _events.Count > 0;
			}
		}
	}

	public TimeSpan RecordedDuration
	{
		get
		{
			lock (_recordLock)
			{
				if (_totalDurationTicks <= 0)
				{
					return TimeSpan.Zero;
				}
				return TimeSpan.FromSeconds((double)_totalDurationTicks / Stopwatch.Frequency);
			}
		}
	}

	public TimeSpan RecordingElapsed => _isRecording ? _recordStopwatch.Elapsed : TimeSpan.Zero;

	internal BackgroundFocusGuard FocusGuard { get; set; }

	public event Action<bool> PlaybackFinished;

	public event Action ClickDispatched;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelHookProc lpfn, IntPtr hMod, uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnhookWindowsHookEx(IntPtr hhk);

	[DllImport("user32.dll")]
	private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

	[DllImport("kernel32.dll", CharSet = CharSet.Auto)]
	private static extern IntPtr GetModuleHandle(string lpModuleName);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

	[DllImport("user32.dll")]
	private static extern IntPtr WindowFromPoint(POINT Point);

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetForegroundWindow(IntPtr hWnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsIconic(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

	[DllImport("user32.dll")]
	private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

	[DllImport("user32.dll")]
	private static extern IntPtr ChildWindowFromPointEx(IntPtr hwndParent, POINT pt, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindow(IntPtr hWnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(IntPtr hWnd);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

	[DllImport("user32.dll")]
	private static extern int MapWindowPoints(IntPtr hWndFrom, IntPtr hWndTo, ref POINT lpPoints, uint cPoints);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern int GetWindowTextLength(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

	public MouseMacroRecorder()
	{
		_mouseProc = MouseHookCallback;
		_keyProc = KeyboardHookCallback;
	}

	public bool StartRecording(IntPtr ignoreWindowHandle = default(IntPtr), bool recordKeyboard = true)
	{
		if (_isRecording || _isPlaying)
		{
			return false;
		}
		_ignoreWindowHandle = ignoreWindowHandle;
		lock (_recordLock)
		{
			_events = new List<RecordedMouseEvent>(4096);
			_totalDurationTicks = 0;
			_recLeftDown = false;
			_recRightDown = false;
			_recMiddleDown = false;
			_recX1Down = false;
			_recX2Down = false;
			_recDownKeys.Clear();
		}
		_recordStopwatch.Restart();
		using (Process process = Process.GetCurrentProcess())
		using (ProcessModule module = process.MainModule)
		{
			IntPtr hMod = module != null ? GetModuleHandle(module.ModuleName) : IntPtr.Zero;
			_mouseHookHandle = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0u);
			if (recordKeyboard)
			{
				_keyHookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, hMod, 0u);
			}
		}
		if (_mouseHookHandle == IntPtr.Zero)
		{
			if (_keyHookHandle != IntPtr.Zero)
			{
				UnhookWindowsHookEx(_keyHookHandle);
				_keyHookHandle = IntPtr.Zero;
			}
			_recordStopwatch.Stop();
			return false;
		}
		_isRecording = true;
		return true;
	}

	public void StopRecording(IntPtr excludeButtonWindowHandle = default(IntPtr))
	{
		if (!_isRecording)
		{
			return;
		}
		_isRecording = false;
		_recordStopwatch.Stop();
		if (_mouseHookHandle != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_mouseHookHandle);
			_mouseHookHandle = IntPtr.Zero;
		}
		if (_keyHookHandle != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_keyHookHandle);
			_keyHookHandle = IntPtr.Zero;
		}
		long endTicks = _recordStopwatch.ElapsedTicks;
		lock (_recordLock)
		{
			if (excludeButtonWindowHandle != IntPtr.Zero && GetWindowRect(excludeButtonWindowHandle, out var rect))
			{
				TrimTrailingButtonClick(rect, endTicks);
			}
			AppendMissingReleases(endTicks);
			PopulateWindowTitlesLocked();
			if (_events.Count > 0)
			{
				long firstTicks = _events[0].OffsetTicks;
				_totalDurationTicks = Math.Max(0L, endTicks - firstTicks);
			}
			else
			{
				_totalDurationTicks = 0L;
			}
		}
	}

	[Serializable]
	public class MacroRecordingData
	{
		public long TotalDurationTimeSpanTicks { get; set; }

		public List<RecordedActionDto> Events { get; set; } = new List<RecordedActionDto>();
	}

	[Serializable]
	public class RecordedActionDto
	{
		public long OffsetTimeSpanTicks { get; set; }

		public MouseActionKind Kind { get; set; }

		public int ScreenX { get; set; }

		public int ScreenY { get; set; }

		public int ClientX { get; set; }

		public int ClientY { get; set; }

		public string WindowTitle { get; set; }

		public uint MouseData { get; set; }

		public uint VkCode { get; set; }

		public uint ScanCode { get; set; }

		public bool IsExtendedKey { get; set; }

		public bool IsSysKey { get; set; }
	}

	public void Clear()
	{
		if (_isRecording || _isPlaying)
		{
			return;
		}
		lock (_recordLock)
		{
			_events.Clear();
			_totalDurationTicks = 0L;
		}
	}

	public bool SaveToFile(string filePath)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return false;
		}
		MacroRecordingData data;
		lock (_recordLock)
		{
			if (_events.Count == 0)
			{
				return false;
			}
			long baseOffset = _events[0].OffsetTicks;
			data = new MacroRecordingData
			{
				TotalDurationTimeSpanTicks = StopwatchTicksToTimeSpanTicks(_totalDurationTicks),
				Events = new List<RecordedActionDto>(_events.Count)
			};
			for (int i = 0; i < _events.Count; i++)
			{
				RecordedMouseEvent ev = _events[i];
				data.Events.Add(new RecordedActionDto
				{
					OffsetTimeSpanTicks = StopwatchTicksToTimeSpanTicks(ev.OffsetTicks - baseOffset),
					Kind = ev.Kind,
					ScreenX = ev.ScreenX,
					ScreenY = ev.ScreenY,
					ClientX = ev.ClientX,
					ClientY = ev.ClientY,
					WindowTitle = ev.WindowTitle ?? string.Empty,
					MouseData = ev.MouseData,
					VkCode = ev.VkCode,
					ScanCode = ev.ScanCode,
					IsExtendedKey = ev.IsExtendedKey,
					IsSysKey = ev.IsSysKey
				});
			}
		}
		try
		{
			string dir = Path.GetDirectoryName(filePath);
			if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
			{
				Directory.CreateDirectory(dir);
			}
			string tempPath = filePath + ".tmp";
			using (FileStream fs = File.Create(tempPath))
			{
				new XmlSerializer(typeof(MacroRecordingData)).Serialize(fs, data);
			}
			if (File.Exists(filePath))
			{
				File.Copy(tempPath, filePath, overwrite: true);
				File.Delete(tempPath);
			}
			else
			{
				File.Move(tempPath, filePath);
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	public bool LoadFromFile(string filePath)
	{
		if (_isRecording || _isPlaying || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
		{
			return false;
		}
		try
		{
			MacroRecordingData data;
			using (FileStream fs = File.OpenRead(filePath))
			{
				data = new XmlSerializer(typeof(MacroRecordingData)).Deserialize(fs) as MacroRecordingData;
			}
			if (data == null || data.Events == null || data.Events.Count == 0)
			{
				return false;
			}
			List<RecordedMouseEvent> loaded = new List<RecordedMouseEvent>(data.Events.Count);
			for (int i = 0; i < data.Events.Count; i++)
			{
				RecordedActionDto dto = data.Events[i];
				loaded.Add(new RecordedMouseEvent
				{
					OffsetTicks = TimeSpanTicksToStopwatchTicks(dto.OffsetTimeSpanTicks),
					Kind = dto.Kind,
					ScreenX = dto.ScreenX,
					ScreenY = dto.ScreenY,
					RootHwnd = IntPtr.Zero,
					TargetChildHwnd = IntPtr.Zero,
					ClientX = dto.ClientX,
					ClientY = dto.ClientY,
					WindowTitle = dto.WindowTitle ?? string.Empty,
					MouseData = dto.MouseData,
					VkCode = dto.VkCode,
					ScanCode = dto.ScanCode,
					IsExtendedKey = dto.IsExtendedKey,
					IsSysKey = dto.IsSysKey
				});
			}
			long durationSwTicks = TimeSpanTicksToStopwatchTicks(data.TotalDurationTimeSpanTicks);
			if (durationSwTicks <= 0 && loaded.Count > 0)
			{
				durationSwTicks = Math.Max(0L, loaded[loaded.Count - 1].OffsetTicks - loaded[0].OffsetTicks);
			}
			lock (_recordLock)
			{
				_events = loaded;
				_totalDurationTicks = durationSwTicks;
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static long StopwatchTicksToTimeSpanTicks(long swTicks)
	{
		if (swTicks <= 0)
		{
			return 0L;
		}
		return (long)Math.Round(swTicks * 10000000.0 / Stopwatch.Frequency);
	}

	private static long TimeSpanTicksToStopwatchTicks(long tsTicks)
	{
		if (tsTicks <= 0)
		{
			return 0L;
		}
		return (long)Math.Round(tsTicks * (double)Stopwatch.Frequency / 10000000.0);
	}

	/// <summary>
	/// Starts playback of the recorded mouse and keyboard actions.
	/// repeatCount: 0 = infinite loop until stopped; 1 = play once; N &gt; 1 = play N times.
	/// </summary>
	public bool StartPlayback(int repeatCount, bool blockingMode)
	{
		if (_isRecording || _isPlaying)
		{
			return false;
		}
		if (repeatCount < 0)
		{
			repeatCount = 0;
		}
		RecordedMouseEvent[] snapshot;
		long totalDurationTicks;
		lock (_recordLock)
		{
			if (_events.Count == 0)
			{
				return false;
			}
			snapshot = _events.ToArray();
			totalDurationTicks = _totalDurationTicks;
		}
		_playbackCts?.Dispose();
		_playbackCts = new CancellationTokenSource();
		CancellationToken token = _playbackCts.Token;
		_isPlaying = true;
		Task.Run(delegate
		{
			bool completedNormally = false;
			try
			{
				PlayLoop(snapshot, totalDurationTicks, repeatCount, blockingMode, token);
				completedNormally = !token.IsCancellationRequested;
			}
			catch (OperationCanceledException)
			{
			}
			catch
			{
			}
			finally
			{
				_isPlaying = false;
				PlaybackFinished?.Invoke(completedNormally);
			}
		}, token);
		return true;
	}

	public void StopPlayback()
	{
		if (!_isPlaying)
		{
			return;
		}
		try
		{
			_playbackCts?.Cancel();
		}
		catch
		{
		}
	}

	private void PlayLoop(RecordedMouseEvent[] events, long totalDurationTicks, int repeatCount, bool blockingMode, CancellationToken token)
	{
		long firstOffset = events[0].OffsetTicks;
		long lastOffset = events[events.Length - 1].OffsetTicks;
		long recordedTailTicks = Math.Max(0L, totalDurationTicks - (lastOffset - firstOffset));
		long minLoopGapTicks = (long)(0.015 * Stopwatch.Frequency);
		long loopTailTicks = Math.Max(minLoopGapTicks, recordedTailTicks);

		bool leftDown = false;
		bool rightDown = false;
		bool middleDown = false;
		bool x1Down = false;
		bool x2Down = false;
		Dictionary<uint, KeyHoldState> downKeys = new Dictionary<uint, KeyHoldState>();

		int lastX = events[0].ScreenX;
		int lastY = events[0].ScreenY;
		IntPtr lastBgTargetHwnd = IntPtr.Zero;
		int lastBgClientX = 0;
		int lastBgClientY = 0;
		IntPtr capturedBgTargetHwnd = IntPtr.Zero;
		IntPtr capturedRootHwnd = IntPtr.Zero;
		Dictionary<long, IntPtr> resolvedRoots = new Dictionary<long, IntPtr>();

		Stopwatch cycleSw = new Stopwatch();
		int iteration = 0;
		try
		{
			while (!token.IsCancellationRequested && (repeatCount == 0 || iteration < repeatCount))
			{
				cycleSw.Restart();
				for (int i = 0; i < events.Length; i++)
				{
					if (token.IsCancellationRequested)
					{
						return;
					}
					RecordedMouseEvent ev = events[i];
					long targetTicks = ev.OffsetTicks - firstOffset;
					if (targetTicks > 0 && !WaitUntilTicks(cycleSw, targetTicks, token))
					{
						return;
					}
					UpdateInputStates(ev, ref leftDown, ref rightDown, ref middleDown, ref x1Down, ref x2Down, downKeys, lastBgTargetHwnd);
					if (blockingMode)
					{
						if (i == 0 || IsKeyKind(ev.Kind) || IsMouseDownKind(ev.Kind))
						{
							IntPtr focusTarget = ResolveTargetRootWindow(ev, resolvedRoots);
							if (focusTarget != IntPtr.Zero && focusTarget != _ignoreWindowHandle && GetForegroundWindow() != focusTarget)
							{
								if (IsIconic(focusTarget))
								{
									ShowWindow(focusTarget, 9);
								}
								SetForegroundWindow(focusTarget);
							}
						}
						DispatchForegroundEvent(ev);
						if (IsMouseDownKind(ev.Kind))
						{
							ClickDispatched?.Invoke();
						}
						if (!IsKeyKind(ev.Kind))
						{
							lastX = ev.ScreenX;
							lastY = ev.ScreenY;
						}
					}
					else if (IsKeyKind(ev.Kind))
					{
						DispatchBackgroundKeyEvent(ev, downKeys, resolvedRoots, lastBgTargetHwnd);
					}
					else
					{
						if (DispatchBackgroundMouseEvent(
							ev,
							leftDown, rightDown, middleDown, x1Down, x2Down,
							resolvedRoots,
							FocusGuard,
							ref capturedBgTargetHwnd,
							ref capturedRootHwnd,
							ref lastBgTargetHwnd,
							ref lastBgClientX,
							ref lastBgClientY) && IsMouseDownKind(ev.Kind))
						{
							ClickDispatched?.Invoke();
						}
					}
				}

				iteration++;
				bool hasMoreIterations = repeatCount == 0 || iteration < repeatCount;
				if (hasMoreIterations && !token.IsCancellationRequested)
				{
					long endCycleTicks = (lastOffset - firstOffset) + loopTailTicks;
					WaitUntilTicks(cycleSw, endCycleTicks, token);
				}
			}
		}
		finally
		{
			if (blockingMode)
			{
				ReleaseForegroundHeldInputs(lastX, lastY, leftDown, rightDown, middleDown, x1Down, x2Down, downKeys);
			}
			else
			{
				ReleaseBackgroundHeldInputs(lastBgTargetHwnd, lastBgClientX, lastBgClientY, leftDown, rightDown, middleDown, x1Down, x2Down, downKeys);
			}
		}
	}

	private struct KeyHoldState
	{
		public uint VkCode;

		public uint ScanCode;

		public bool IsExtended;

		public bool IsSysKey;

		public IntPtr TargetHwnd;
	}

	private static bool IsKeyKind(MouseActionKind kind)
	{
		return kind == MouseActionKind.KeyDown || kind == MouseActionKind.KeyUp;
	}

	private static bool IsMouseDownKind(MouseActionKind kind)
	{
		return kind == MouseActionKind.LeftDown ||
			kind == MouseActionKind.RightDown ||
			kind == MouseActionKind.MiddleDown ||
			kind == MouseActionKind.XButtonDown;
	}

	private static bool WaitUntilTicks(Stopwatch sw, long targetTicks, CancellationToken token)
	{
		while (!token.IsCancellationRequested)
		{
			long remainingTicks = targetTicks - sw.ElapsedTicks;
			if (remainingTicks <= 0)
			{
				return true;
			}
			double remainingMs = remainingTicks * 1000.0 / Stopwatch.Frequency;
			if (remainingMs > 18.0)
			{
				int waitMs = Math.Max(1, (int)(remainingMs - 15.0));
				if (token.WaitHandle.WaitOne(waitMs))
				{
					return false;
				}
			}
			else
			{
				Thread.SpinWait(20);
			}
		}
		return false;
	}

	private static void DispatchBackgroundKeyEvent(
		RecordedMouseEvent ev,
		Dictionary<uint, KeyHoldState> downKeys,
		Dictionary<long, IntPtr> resolvedRoots,
		IntPtr lastBgMouseTargetHwnd)
	{
		IntPtr targetHwnd = ResolveBackgroundKeyTarget(ev, resolvedRoots, lastBgMouseTargetHwnd);
		if (targetHwnd == IntPtr.Zero)
		{
			return;
		}
		if (ev.Kind == MouseActionKind.KeyDown)
		{
			downKeys[ev.VkCode] = new KeyHoldState
			{
				VkCode = ev.VkCode,
				ScanCode = ev.ScanCode,
				IsExtended = ev.IsExtendedKey,
				IsSysKey = ev.IsSysKey,
				TargetHwnd = targetHwnd
			};
		}
		bool isUp = ev.Kind == MouseActionKind.KeyUp;
		uint msg = ev.IsSysKey
			? (isUp ? (uint)WM_SYSKEYUP : (uint)WM_SYSKEYDOWN)
			: (isUp ? (uint)WM_KEYUP : (uint)WM_KEYDOWN);
		IntPtr lParam = BuildKeyLParam(ev.ScanCode, ev.IsExtendedKey, ev.IsSysKey, isUp);
		PostMessage(targetHwnd, msg, (IntPtr)(int)ev.VkCode, lParam);
	}

	private static IntPtr ResolveBackgroundKeyTarget(RecordedMouseEvent ev, Dictionary<long, IntPtr> resolvedRoots, IntPtr lastBgMouseTargetHwnd)
	{
		if (ev.TargetChildHwnd != IntPtr.Zero && IsWindow(ev.TargetChildHwnd))
		{
			return ev.TargetChildHwnd;
		}
		IntPtr rootHwnd = ResolveTargetRootWindow(ev, resolvedRoots);
		if (rootHwnd != IntPtr.Zero)
		{
			if (ev.ClientX != 0 || ev.ClientY != 0)
			{
				IntPtr child = ResolveDeepestChildAt(rootHwnd, ev.ClientX, ev.ClientY, out _, out _);
				if (child != IntPtr.Zero)
				{
					return child;
				}
			}
			IntPtr focused = GetFocusedChildOfWindow(rootHwnd);
			return focused != IntPtr.Zero ? focused : rootHwnd;
		}
		if (lastBgMouseTargetHwnd != IntPtr.Zero && IsWindow(lastBgMouseTargetHwnd))
		{
			return lastBgMouseTargetHwnd;
		}
		return IntPtr.Zero;
	}

	private static IntPtr BuildKeyLParam(uint scanCode, bool isExtended, bool isSysKey, bool isUp)
	{
		uint lp = 1u | ((scanCode & 0xFFu) << 16);
		if (isExtended) lp |= 1u << 24;
		if (isSysKey) lp |= 1u << 29;
		if (isUp) lp |= (1u << 30) | (1u << 31);
		return (IntPtr)unchecked((int)lp);
	}

	private static bool DispatchBackgroundMouseEvent(
		RecordedMouseEvent ev,
		bool leftDown,
		bool rightDown,
		bool middleDown,
		bool x1Down,
		bool x2Down,
		Dictionary<long, IntPtr> resolvedRoots,
		BackgroundFocusGuard focusGuard,
		ref IntPtr capturedTargetHwnd,
		ref IntPtr capturedRootHwnd,
		ref IntPtr lastTargetHwnd,
		ref int lastTargetX,
		ref int lastTargetY)
	{
		bool anyButtonDownNow = leftDown || rightDown || middleDown || x1Down || x2Down;
		bool isDownEvent = IsMouseDownKind(ev.Kind);

		IntPtr rootHwnd = ResolveTargetRootWindow(ev, resolvedRoots);
		if (rootHwnd == IntPtr.Zero && !isDownEvent && capturedRootHwnd != IntPtr.Zero && IsWindow(capturedRootHwnd))
		{
			rootHwnd = capturedRootHwnd;
		}
		if (rootHwnd == IntPtr.Zero)
		{
			return false;
		}

		IntPtr targetHwnd;
		int targetX;
		int targetY;

		if (!isDownEvent && capturedTargetHwnd != IntPtr.Zero && IsWindow(capturedTargetHwnd))
		{
			targetHwnd = capturedTargetHwnd;
			IntPtr srcRoot = capturedRootHwnd != IntPtr.Zero && IsWindow(capturedRootHwnd) ? capturedRootHwnd : rootHwnd;
			if (ev.RootHwnd != IntPtr.Zero && ev.RootHwnd == srcRoot)
			{
				POINT ptInRoot = new POINT { X = ev.ClientX, Y = ev.ClientY };
				if (targetHwnd != srcRoot)
				{
					MapWindowPoints(srcRoot, targetHwnd, ref ptInRoot, 1u);
				}
				targetX = ptInRoot.X;
				targetY = ptInRoot.Y;
			}
			else
			{
				POINT ptScreen = new POINT { X = ev.ScreenX, Y = ev.ScreenY };
				ScreenToClient(targetHwnd, ref ptScreen);
				targetX = ptScreen.X;
				targetY = ptScreen.Y;
			}
		}
		else
		{
			targetHwnd = ResolveDeepestChildAt(rootHwnd, ev.ClientX, ev.ClientY, out targetX, out targetY);
			if (isDownEvent)
			{
				capturedTargetHwnd = targetHwnd;
				capturedRootHwnd = rootHwnd;
			}
		}

		if (!anyButtonDownNow)
		{
			capturedTargetHwnd = IntPtr.Zero;
			capturedRootHwnd = IntPtr.Zero;
		}

		if (targetHwnd == IntPtr.Zero)
		{
			return false;
		}

		uint keyFlags = BuildMouseKeyState(leftDown, rightDown, middleDown, x1Down, x2Down);
		IntPtr clientLParam = MakeLParam(targetX, targetY);
		bool guardFocus = ev.Kind != MouseActionKind.Move;
		if (guardFocus)
		{
			focusGuard?.BeforeBackgroundAction(rootHwnd);
		}
		if (isDownEvent)
		{
			uint preMoveFlags = keyFlags & ~GetButtonMask(ev.Kind, ev.MouseData);
			PostMessage(targetHwnd, WM_MOUSEMOVE, (IntPtr)preMoveFlags, clientLParam);
		}

		bool posted = false;
		switch (ev.Kind)
		{
		case MouseActionKind.Move:
			posted = PostMessage(targetHwnd, WM_MOUSEMOVE, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.LeftDown:
			posted = PostMessage(targetHwnd, WM_LBUTTONDOWN, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.LeftUp:
			posted = PostMessage(targetHwnd, WM_LBUTTONUP, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.RightDown:
			posted = PostMessage(targetHwnd, WM_RBUTTONDOWN, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.RightUp:
			posted = PostMessage(targetHwnd, WM_RBUTTONUP, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.MiddleDown:
			posted = PostMessage(targetHwnd, WM_MBUTTONDOWN, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.MiddleUp:
			posted = PostMessage(targetHwnd, WM_MBUTTONUP, (IntPtr)keyFlags, clientLParam);
			break;
		case MouseActionKind.XButtonDown:
		{
			uint wp = ((ev.MouseData & 0xFFFFu) << 16) | keyFlags;
			posted = PostMessage(targetHwnd, WM_XBUTTONDOWN, (IntPtr)wp, clientLParam);
			break;
		}
		case MouseActionKind.XButtonUp:
		{
			uint wp = ((ev.MouseData & 0xFFFFu) << 16) | keyFlags;
			posted = PostMessage(targetHwnd, WM_XBUTTONUP, (IntPtr)wp, clientLParam);
			break;
		}
		case MouseActionKind.Wheel:
		case MouseActionKind.HorizontalWheel:
		{
			POINT screenPt = new POINT { X = ev.ClientX, Y = ev.ClientY };
			ClientToScreen(rootHwnd, ref screenPt);
			uint wp = ((ev.MouseData & 0xFFFFu) << 16) | keyFlags;
			IntPtr screenLParam = MakeLParam(screenPt.X, screenPt.Y);
			uint msg = ev.Kind == MouseActionKind.Wheel ? (uint)WM_MOUSEWHEEL : (uint)WM_MOUSEHWHEEL;
			posted = PostMessage(targetHwnd, msg, (IntPtr)wp, screenLParam);
			break;
		}
		}

		if (guardFocus)
		{
			focusGuard?.AfterBackgroundAction(rootHwnd, posted);
		}

		lastTargetHwnd = targetHwnd;
		lastTargetX = targetX;
		lastTargetY = targetY;
		return posted;
	}

	private static uint GetButtonMask(MouseActionKind kind, uint mouseData)
	{
		switch (kind)
		{
		case MouseActionKind.LeftDown: return MK_LBUTTON;
		case MouseActionKind.RightDown: return MK_RBUTTON;
		case MouseActionKind.MiddleDown: return MK_MBUTTON;
		case MouseActionKind.XButtonDown:
			if (mouseData == 1u) return MK_XBUTTON1;
			if (mouseData == 2u) return MK_XBUTTON2;
			return 0u;
		default: return 0u;
		}
	}

	/// <summary>
	/// Dispatches a single background left-click to the deepest enabled visible child window at root client coordinates.
	/// </summary>
	internal static bool SendBackgroundLeftClick(IntPtr rootHwnd, int rootClientX, int rootClientY)
	{
		if (rootHwnd == IntPtr.Zero || !IsWindow(rootHwnd))
		{
			return false;
		}
		IntPtr targetHwnd = ResolveDeepestChildAt(rootHwnd, rootClientX, rootClientY, out int targetX, out int targetY);
		if (targetHwnd == IntPtr.Zero || !IsWindow(targetHwnd))
		{
			return false;
		}
		IntPtr clientLParam = MakeLParam(targetX, targetY);
		PostMessage(targetHwnd, WM_MOUSEMOVE, IntPtr.Zero, clientLParam);
		if (!PostMessage(targetHwnd, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, clientLParam))
		{
			return false;
		}
		return PostMessage(targetHwnd, WM_LBUTTONUP, IntPtr.Zero, clientLParam);
	}

	private static IntPtr ResolveTargetRootWindow(RecordedMouseEvent ev, Dictionary<long, IntPtr> resolvedRoots)
	{
		long origKey = ev.RootHwnd.ToInt64();
		if (ev.RootHwnd != IntPtr.Zero && IsWindow(ev.RootHwnd))
		{
			return ev.RootHwnd;
		}
		if (origKey != 0 && resolvedRoots.TryGetValue(origKey, out var cached) && IsWindow(cached))
		{
			return cached;
		}
		if (!string.IsNullOrWhiteSpace(ev.WindowTitle))
		{
			IntPtr found = FindWindowByApproxTitle(ev.WindowTitle);
			if (found != IntPtr.Zero)
			{
				if (origKey != 0)
				{
					resolvedRoots[origKey] = found;
				}
				return found;
			}
		}
		return IntPtr.Zero;
	}

	private static IntPtr GetFocusedChildOfWindow(IntPtr rootHwnd)
	{
		if (rootHwnd == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}
		uint tid = GetWindowThreadProcessId(rootHwnd, IntPtr.Zero);
		if (tid == 0)
		{
			return IntPtr.Zero;
		}
		GUITHREADINFO gti = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
		if (GetGUIThreadInfo(tid, ref gti) && gti.hwndFocus != IntPtr.Zero)
		{
			return gti.hwndFocus;
		}
		return IntPtr.Zero;
	}

	private static IntPtr ResolveDeepestChildAt(IntPtr rootHwnd, int rootClientX, int rootClientY, out int childX, out int childY)
	{
		IntPtr current = rootHwnd;
		POINT pt = new POINT { X = rootClientX, Y = rootClientY };
		for (int depth = 0; depth < 16; depth++)
		{
			IntPtr child = ChildWindowFromPointEx(current, pt, CWP_SKIPINVISIBLE | CWP_SKIPDISABLED);
			if (child == IntPtr.Zero || child == current)
			{
				break;
			}
			MapWindowPoints(current, child, ref pt, 1u);
			current = child;
		}
		childX = pt.X;
		childY = pt.Y;
		return current;
	}

	private static void ReleaseBackgroundHeldInputs(
		IntPtr targetHwnd,
		int x,
		int y,
		bool leftDown,
		bool rightDown,
		bool middleDown,
		bool x1Down,
		bool x2Down,
		Dictionary<uint, KeyHoldState> downKeys)
	{
		if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd))
		{
			IntPtr lParam = MakeLParam(x, y);
			if (leftDown) PostMessage(targetHwnd, WM_LBUTTONUP, IntPtr.Zero, lParam);
			if (rightDown) PostMessage(targetHwnd, WM_RBUTTONUP, IntPtr.Zero, lParam);
			if (middleDown) PostMessage(targetHwnd, WM_MBUTTONUP, IntPtr.Zero, lParam);
			if (x1Down) PostMessage(targetHwnd, WM_XBUTTONUP, (IntPtr)(1u << 16), lParam);
			if (x2Down) PostMessage(targetHwnd, WM_XBUTTONUP, (IntPtr)(2u << 16), lParam);
		}
		foreach (KeyHoldState ks in downKeys.Values)
		{
			if (ks.TargetHwnd != IntPtr.Zero && IsWindow(ks.TargetHwnd))
			{
				uint msg = ks.IsSysKey ? (uint)WM_SYSKEYUP : (uint)WM_KEYUP;
				IntPtr lp = BuildKeyLParam(ks.ScanCode, ks.IsExtended, ks.IsSysKey, isUp: true);
				PostMessage(ks.TargetHwnd, msg, (IntPtr)(int)ks.VkCode, lp);
			}
		}
		downKeys.Clear();
	}

	private static uint BuildMouseKeyState(bool leftDown, bool rightDown, bool middleDown, bool x1Down, bool x2Down)
	{
		uint flags = 0u;
		if (leftDown) flags |= MK_LBUTTON;
		if (rightDown) flags |= MK_RBUTTON;
		if (middleDown) flags |= MK_MBUTTON;
		if (x1Down) flags |= MK_XBUTTON1;
		if (x2Down) flags |= MK_XBUTTON2;
		return flags;
	}

	private static IntPtr MakeLParam(int x, int y)
	{
		return (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
	}

	private static IntPtr FindWindowByApproxTitle(string savedTitle)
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
				int len = GetWindowTextLength(hWnd);
				if (len <= 0)
				{
					return true;
				}
				StringBuilder sb = new StringBuilder(len + 1);
				GetWindowText(hWnd, sb, sb.Capacity);
				string title = sb.ToString();
				if (string.IsNullOrWhiteSpace(title))
				{
					return true;
				}
				if (title.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0 || target.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0)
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

	private static void DispatchForegroundEvent(RecordedMouseEvent ev)
	{
		if (IsKeyKind(ev.Kind))
		{
			uint kFlags = 0u;
			if (ev.IsExtendedKey) kFlags |= KEYEVENTF_EXTENDEDKEY;
			if (ev.Kind == MouseActionKind.KeyUp) kFlags |= KEYEVENTF_KEYUP;
			SendKeyRaw((ushort)ev.VkCode, (ushort)ev.ScanCode, kFlags);
			return;
		}
		uint flags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
		uint data = 0u;
		switch (ev.Kind)
		{
		case MouseActionKind.Move:
			break;
		case MouseActionKind.LeftDown:
			flags |= MOUSEEVENTF_LEFTDOWN;
			break;
		case MouseActionKind.LeftUp:
			flags |= MOUSEEVENTF_LEFTUP;
			break;
		case MouseActionKind.RightDown:
			flags |= MOUSEEVENTF_RIGHTDOWN;
			break;
		case MouseActionKind.RightUp:
			flags |= MOUSEEVENTF_RIGHTUP;
			break;
		case MouseActionKind.MiddleDown:
			flags |= MOUSEEVENTF_MIDDLEDOWN;
			break;
		case MouseActionKind.MiddleUp:
			flags |= MOUSEEVENTF_MIDDLEUP;
			break;
		case MouseActionKind.Wheel:
			flags |= MOUSEEVENTF_WHEEL;
			data = ev.MouseData;
			break;
		case MouseActionKind.HorizontalWheel:
			flags |= MOUSEEVENTF_HWHEEL;
			data = ev.MouseData;
			break;
		case MouseActionKind.XButtonDown:
			flags |= MOUSEEVENTF_XDOWN;
			data = ev.MouseData;
			break;
		case MouseActionKind.XButtonUp:
			flags |= MOUSEEVENTF_XUP;
			data = ev.MouseData;
			break;
		}
		SendMouseRaw(ev.ScreenX, ev.ScreenY, flags, data);
	}

	private static void ReleaseForegroundHeldInputs(
		int x,
		int y,
		bool leftDown,
		bool rightDown,
		bool middleDown,
		bool x1Down,
		bool x2Down,
		Dictionary<uint, KeyHoldState> downKeys)
	{
		if (leftDown) SendMouseRaw(x, y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_LEFTUP, 0u);
		if (rightDown) SendMouseRaw(x, y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_RIGHTUP, 0u);
		if (middleDown) SendMouseRaw(x, y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_MIDDLEUP, 0u);
		if (x1Down) SendMouseRaw(x, y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_XUP, 1u);
		if (x2Down) SendMouseRaw(x, y, MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_XUP, 2u);
		foreach (KeyHoldState ks in downKeys.Values)
		{
			uint flags = KEYEVENTF_KEYUP | (ks.IsExtended ? KEYEVENTF_EXTENDEDKEY : 0u);
			SendKeyRaw((ushort)ks.VkCode, (ushort)ks.ScanCode, flags);
		}
		downKeys.Clear();
	}

	private static void UpdateInputStates(
		RecordedMouseEvent ev,
		ref bool leftDown,
		ref bool rightDown,
		ref bool middleDown,
		ref bool x1Down,
		ref bool x2Down,
		Dictionary<uint, KeyHoldState> downKeys,
		IntPtr fallbackTargetHwnd)
	{
		switch (ev.Kind)
		{
		case MouseActionKind.LeftDown:
			leftDown = true;
			break;
		case MouseActionKind.LeftUp:
			leftDown = false;
			break;
		case MouseActionKind.RightDown:
			rightDown = true;
			break;
		case MouseActionKind.RightUp:
			rightDown = false;
			break;
		case MouseActionKind.MiddleDown:
			middleDown = true;
			break;
		case MouseActionKind.MiddleUp:
			middleDown = false;
			break;
		case MouseActionKind.XButtonDown:
			if (ev.MouseData == 1u) x1Down = true;
			else if (ev.MouseData == 2u) x2Down = true;
			break;
		case MouseActionKind.XButtonUp:
			if (ev.MouseData == 1u) x1Down = false;
			else if (ev.MouseData == 2u) x2Down = false;
			break;
		case MouseActionKind.KeyDown:
			downKeys[ev.VkCode] = new KeyHoldState
			{
				VkCode = ev.VkCode,
				ScanCode = ev.ScanCode,
				IsExtended = ev.IsExtendedKey,
				IsSysKey = ev.IsSysKey,
				TargetHwnd = ev.TargetChildHwnd != IntPtr.Zero ? ev.TargetChildHwnd : fallbackTargetHwnd
			};
			break;
		case MouseActionKind.KeyUp:
			downKeys.Remove(ev.VkCode);
			break;
		}
	}

	private static void SendMouseRaw(int x, int y, uint flags, uint mouseData)
	{
		int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
		int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
		int vw = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
		int vh = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

		int dx = ClampAbsoluteCoord((int)Math.Floor(((x - vx) + 0.5) * 65536.0 / vw));
		int dy = ClampAbsoluteCoord((int)Math.Floor(((y - vy) + 0.5) * 65536.0 / vh));

		uint moveOnlyFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
		uint actionFlags = flags & ~moveOnlyFlags;
		if (actionFlags != 0u)
		{
			INPUT[] inputs = new INPUT[2];
			inputs[0].type = INPUT_MOUSE;
			inputs[0].u.mi.dx = dx;
			inputs[0].u.mi.dy = dy;
			inputs[0].u.mi.dwFlags = moveOnlyFlags;
			inputs[0].u.mi.dwExtraInfo = MacroExtraInfo;

			inputs[1].type = INPUT_MOUSE;
			inputs[1].u.mi.dx = dx;
			inputs[1].u.mi.dy = dy;
			inputs[1].u.mi.mouseData = mouseData;
			inputs[1].u.mi.dwFlags = actionFlags;
			inputs[1].u.mi.dwExtraInfo = MacroExtraInfo;
			SendInput(2u, inputs, Marshal.SizeOf(typeof(INPUT)));
			return;
		}

		INPUT[] moveInput = new INPUT[1];
		moveInput[0].type = INPUT_MOUSE;
		moveInput[0].u.mi.dx = dx;
		moveInput[0].u.mi.dy = dy;
		moveInput[0].u.mi.mouseData = mouseData;
		moveInput[0].u.mi.dwFlags = flags;
		moveInput[0].u.mi.dwExtraInfo = MacroExtraInfo;
		SendInput(1u, moveInput, Marshal.SizeOf(typeof(INPUT)));
	}

	private static void SendKeyRaw(ushort vk, ushort scan, uint flags)
	{
		INPUT[] inputs = new INPUT[1];
		inputs[0].type = INPUT_KEYBOARD;
		inputs[0].u.ki.wVk = vk;
		inputs[0].u.ki.wScan = scan;
		inputs[0].u.ki.dwFlags = flags;
		inputs[0].u.ki.dwExtraInfo = MacroExtraInfo;
		SendInput(1u, inputs, Marshal.SizeOf(typeof(INPUT)));
	}

	private static int ClampAbsoluteCoord(int value)
	{
		if (value < 0) return 0;
		if (value > 65535) return 65535;
		return value;
	}

	private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
	{
		if (nCode >= 0 && _isRecording)
		{
			MSLLHOOKSTRUCT info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
			if ((info.flags & LLMHF_INJECTED) == 0 && info.dwExtraInfo != MacroExtraInfo)
			{
				int msg = wParam.ToInt32();
				if (TryTranslateMouseMessage(msg, info.mouseData, out var kind, out var mouseData))
				{
					IntPtr rawWnd = WindowFromPoint(info.pt);
					IntPtr rootHwnd = rawWnd != IntPtr.Zero ? GetAncestor(rawWnd, GA_ROOT) : IntPtr.Zero;
					if (rootHwnd == IntPtr.Zero)
					{
						rootHwnd = rawWnd;
					}
					if (_ignoreWindowHandle != IntPtr.Zero && rootHwnd == _ignoreWindowHandle)
					{
						return CallNextHookEx(_mouseHookHandle, nCode, wParam, lParam);
					}
					POINT clientPt = info.pt;
					if (rootHwnd != IntPtr.Zero)
					{
						ScreenToClient(rootHwnd, ref clientPt);
					}
					long offsetTicks = _recordStopwatch.ElapsedTicks;
					lock (_recordLock)
					{
						if (_isRecording)
						{
							RecordedMouseEvent ev = new RecordedMouseEvent
							{
								OffsetTicks = offsetTicks,
								Kind = kind,
								ScreenX = info.pt.X,
								ScreenY = info.pt.Y,
								RootHwnd = rootHwnd,
								TargetChildHwnd = rawWnd,
								ClientX = clientPt.X,
								ClientY = clientPt.Y,
								MouseData = mouseData
							};
							_events.Add(ev);
							UpdateRecordMouseButtons(ev);
						}
					}
				}
			}
		}
		return CallNextHookEx(_mouseHookHandle, nCode, wParam, lParam);
	}

	private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
	{
		if (nCode >= 0 && _isRecording)
		{
			KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
			if ((info.flags & LLKHF_INJECTED) == 0 && info.dwExtraInfo != MacroExtraInfo)
			{
				if (info.vkCode != VK_F7 && info.vkCode != VK_F8 && info.vkCode != VK_ESCAPE)
				{
					int msg = wParam.ToInt32();
					bool isDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
					bool isUp = msg == WM_KEYUP || msg == WM_SYSKEYUP;
					if (isDown || isUp)
					{
						IntPtr fgRoot = GetForegroundWindow();
						if (_ignoreWindowHandle != IntPtr.Zero && fgRoot == _ignoreWindowHandle)
						{
							return CallNextHookEx(_keyHookHandle, nCode, wParam, lParam);
						}
						IntPtr focusChild = GetFocusedChildOfWindow(fgRoot);
						if (focusChild == IntPtr.Zero)
						{
							focusChild = fgRoot;
						}
						int relX = 0;
						int relY = 0;
						if (fgRoot != IntPtr.Zero && focusChild != IntPtr.Zero && GetWindowRect(focusChild, out var rc))
						{
							POINT center = new POINT { X = (rc.Left + rc.Right) / 2, Y = (rc.Top + rc.Bottom) / 2 };
							ScreenToClient(fgRoot, ref center);
							relX = center.X;
							relY = center.Y;
						}
						long offsetTicks = _recordStopwatch.ElapsedTicks;
						bool isExtended = (info.flags & LLKHF_EXTENDED) != 0;
						bool isSysKey = msg == WM_SYSKEYDOWN || msg == WM_SYSKEYUP;
						lock (_recordLock)
						{
							if (_isRecording)
							{
								RecordedMouseEvent ev = new RecordedMouseEvent
								{
									OffsetTicks = offsetTicks,
									Kind = isDown ? MouseActionKind.KeyDown : MouseActionKind.KeyUp,
									RootHwnd = fgRoot,
									TargetChildHwnd = focusChild,
									ClientX = relX,
									ClientY = relY,
									VkCode = info.vkCode,
									ScanCode = info.scanCode,
									IsExtendedKey = isExtended,
									IsSysKey = isSysKey
								};
								_events.Add(ev);
								if (isDown)
								{
									_recDownKeys[ev.VkCode] = ev;
								}
								else
								{
									_recDownKeys.Remove(ev.VkCode);
								}
							}
						}
					}
				}
			}
		}
		return CallNextHookEx(_keyHookHandle, nCode, wParam, lParam);
	}

	private void UpdateRecordMouseButtons(RecordedMouseEvent ev)
	{
		switch (ev.Kind)
		{
		case MouseActionKind.LeftDown: _recLeftDown = true; break;
		case MouseActionKind.LeftUp: _recLeftDown = false; break;
		case MouseActionKind.RightDown: _recRightDown = true; break;
		case MouseActionKind.RightUp: _recRightDown = false; break;
		case MouseActionKind.MiddleDown: _recMiddleDown = true; break;
		case MouseActionKind.MiddleUp: _recMiddleDown = false; break;
		case MouseActionKind.XButtonDown:
			if (ev.MouseData == 1u) _recX1Down = true;
			else if (ev.MouseData == 2u) _recX2Down = true;
			break;
		case MouseActionKind.XButtonUp:
			if (ev.MouseData == 1u) _recX1Down = false;
			else if (ev.MouseData == 2u) _recX2Down = false;
			break;
		}
	}

	private void PopulateWindowTitlesLocked()
	{
		Dictionary<IntPtr, string> titleCache = new Dictionary<IntPtr, string>();
		for (int i = 0; i < _events.Count; i++)
		{
			RecordedMouseEvent ev = _events[i];
			if (ev.RootHwnd != IntPtr.Zero)
			{
				if (!titleCache.TryGetValue(ev.RootHwnd, out var title))
				{
					title = SafeGetWindowTitle(ev.RootHwnd);
					titleCache[ev.RootHwnd] = title;
				}
				ev.WindowTitle = title;
				_events[i] = ev;
			}
		}
	}

	private static string SafeGetWindowTitle(IntPtr hWnd)
	{
		try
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
		catch
		{
			return string.Empty;
		}
	}

	private static bool TryTranslateMouseMessage(int msg, uint rawMouseData, out MouseActionKind kind, out uint mouseData)
	{
		mouseData = 0u;
		switch (msg)
		{
		case WM_MOUSEMOVE:
			kind = MouseActionKind.Move;
			return true;
		case WM_LBUTTONDOWN:
			kind = MouseActionKind.LeftDown;
			return true;
		case WM_LBUTTONUP:
			kind = MouseActionKind.LeftUp;
			return true;
		case WM_RBUTTONDOWN:
			kind = MouseActionKind.RightDown;
			return true;
		case WM_RBUTTONUP:
			kind = MouseActionKind.RightUp;
			return true;
		case WM_MBUTTONDOWN:
			kind = MouseActionKind.MiddleDown;
			return true;
		case WM_MBUTTONUP:
			kind = MouseActionKind.MiddleUp;
			return true;
		case WM_MOUSEWHEEL:
			kind = MouseActionKind.Wheel;
			mouseData = (uint)(int)(short)(rawMouseData >> 16);
			return true;
		case WM_MOUSEHWHEEL:
			kind = MouseActionKind.HorizontalWheel;
			mouseData = (uint)(int)(short)(rawMouseData >> 16);
			return true;
		case WM_XBUTTONDOWN:
			kind = MouseActionKind.XButtonDown;
			mouseData = (ushort)(rawMouseData >> 16);
			return true;
		case WM_XBUTTONUP:
			kind = MouseActionKind.XButtonUp;
			mouseData = (ushort)(rawMouseData >> 16);
			return true;
		default:
			kind = MouseActionKind.Move;
			return false;
		}
	}

	private void TrimTrailingButtonClick(RECT buttonWindowRect, long stopTicks)
	{
		long maxAgeTicks = (long)(1.5 * Stopwatch.Frequency);
		for (int i = _events.Count - 1; i >= 0; i--)
		{
			if (stopTicks - _events[i].OffsetTicks > maxAgeTicks)
			{
				break;
			}
			RecordedMouseEvent ev = _events[i];
			if (ev.Kind == MouseActionKind.LeftDown &&
				ev.ScreenX >= buttonWindowRect.Left && ev.ScreenX <= buttonWindowRect.Right &&
				ev.ScreenY >= buttonWindowRect.Top && ev.ScreenY <= buttonWindowRect.Bottom)
			{
				_events.RemoveRange(i, _events.Count - i);
				_recLeftDown = false;
				break;
			}
		}
	}

	private void AppendMissingReleases(long endTicks)
	{
		if (_events.Count == 0)
		{
			return;
		}
		RecordedMouseEvent last = _events[_events.Count - 1];
		if (_recLeftDown)
		{
			_events.Add(new RecordedMouseEvent { OffsetTicks = endTicks, Kind = MouseActionKind.LeftUp, ScreenX = last.ScreenX, ScreenY = last.ScreenY, RootHwnd = last.RootHwnd, TargetChildHwnd = last.TargetChildHwnd, ClientX = last.ClientX, ClientY = last.ClientY });
			_recLeftDown = false;
		}
		if (_recRightDown)
		{
			_events.Add(new RecordedMouseEvent { OffsetTicks = endTicks, Kind = MouseActionKind.RightUp, ScreenX = last.ScreenX, ScreenY = last.ScreenY, RootHwnd = last.RootHwnd, TargetChildHwnd = last.TargetChildHwnd, ClientX = last.ClientX, ClientY = last.ClientY });
			_recRightDown = false;
		}
		if (_recMiddleDown)
		{
			_events.Add(new RecordedMouseEvent { OffsetTicks = endTicks, Kind = MouseActionKind.MiddleUp, ScreenX = last.ScreenX, ScreenY = last.ScreenY, RootHwnd = last.RootHwnd, TargetChildHwnd = last.TargetChildHwnd, ClientX = last.ClientX, ClientY = last.ClientY });
			_recMiddleDown = false;
		}
		if (_recX1Down)
		{
			_events.Add(new RecordedMouseEvent { OffsetTicks = endTicks, Kind = MouseActionKind.XButtonUp, ScreenX = last.ScreenX, ScreenY = last.ScreenY, RootHwnd = last.RootHwnd, TargetChildHwnd = last.TargetChildHwnd, ClientX = last.ClientX, ClientY = last.ClientY, MouseData = 1u });
			_recX1Down = false;
		}
		if (_recX2Down)
		{
			_events.Add(new RecordedMouseEvent { OffsetTicks = endTicks, Kind = MouseActionKind.XButtonUp, ScreenX = last.ScreenX, ScreenY = last.ScreenY, RootHwnd = last.RootHwnd, TargetChildHwnd = last.TargetChildHwnd, ClientX = last.ClientX, ClientY = last.ClientY, MouseData = 2u });
			_recX2Down = false;
		}
		foreach (RecordedMouseEvent downEv in _recDownKeys.Values)
		{
			_events.Add(new RecordedMouseEvent
			{
				OffsetTicks = endTicks,
				Kind = MouseActionKind.KeyUp,
				RootHwnd = downEv.RootHwnd,
				TargetChildHwnd = downEv.TargetChildHwnd,
				ClientX = downEv.ClientX,
				ClientY = downEv.ClientY,
				VkCode = downEv.VkCode,
				ScanCode = downEv.ScanCode,
				IsExtendedKey = downEv.IsExtendedKey,
				IsSysKey = downEv.IsSysKey
			});
		}
		_recDownKeys.Clear();
	}

	public void Dispose()
	{
		StopRecording();
		StopPlayback();
	}
}
}
