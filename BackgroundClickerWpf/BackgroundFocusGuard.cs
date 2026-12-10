using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace BackgroundClicker.Wpf
{
	/// <summary>
	/// Prevents background-clicked target windows from stealing foreground focus or jumping above the app/active window.
	/// </summary>
	internal sealed class BackgroundFocusGuard : IDisposable
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct LASTINPUTINFO
		{
			public uint cbSize;

			public uint dwTime;
		}

		private const uint GW_HWNDPREV = 3u;

		private const uint LSFW_LOCK = 1u;

		private const uint LSFW_UNLOCK = 2u;

		private const uint SWP_NOSIZE = 0x0001u;

		private const uint SWP_NOMOVE = 0x0002u;

		private const uint SWP_NOACTIVATE = 0x0010u;

		private readonly Dispatcher _dispatcher;

		private readonly Func<IntPtr> _appWindowHandleProvider;

		private readonly DispatcherTimer _guardTimer;

		private IntPtr _pendingTargetHwnd = IntPtr.Zero;

		private IntPtr _pendingPrevFgHwnd = IntPtr.Zero;

		private uint _pendingInputTick;

		private bool _pendingTargetWasAboveApp;

		private bool _pendingTargetWasAboveFg;

		private IntPtr _guardTargetHwnd = IntPtr.Zero;

		private IntPtr _guardPrevFgHwnd = IntPtr.Zero;

		private uint _guardInputTick;

		private bool _guardTargetWasAboveApp;

		private bool _guardTargetWasAboveFg;

		private int _guardChecksRemaining;

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool IsWindow(IntPtr hWnd);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool IsWindowVisible(IntPtr hWnd);

		[DllImport("user32.dll")]
		private static extern IntPtr GetForegroundWindow();

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool SetForegroundWindow(IntPtr hWnd);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool IsIconic(IntPtr hWnd);

		[DllImport("user32.dll")]
		private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool LockSetForegroundWindow(uint uLockCode);

		public BackgroundFocusGuard(Dispatcher dispatcher, Func<IntPtr> appWindowHandleProvider)
		{
			_dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
			_appWindowHandleProvider = appWindowHandleProvider ?? throw new ArgumentNullException(nameof(appWindowHandleProvider));
			_guardTimer = new DispatcherTimer(DispatcherPriority.Send, _dispatcher)
			{
				Interval = TimeSpan.FromMilliseconds(35)
			};
			_guardTimer.Tick += GuardTimer_Tick;
		}

		public void BeforeBackgroundAction(IntPtr targetRootHwnd)
		{
			if (targetRootHwnd == IntPtr.Zero || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
			{
				return;
			}
			if (_dispatcher.CheckAccess())
			{
				BeforeBackgroundActionCore(targetRootHwnd);
				return;
			}
			try
			{
				_dispatcher.Invoke((Action)(() => BeforeBackgroundActionCore(targetRootHwnd)), DispatcherPriority.Send, System.Threading.CancellationToken.None, TimeSpan.FromMilliseconds(50));
			}
			catch
			{
			}
		}

		public void AfterBackgroundAction(IntPtr targetRootHwnd, bool succeeded = true)
		{
			if (targetRootHwnd == IntPtr.Zero || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
			{
				return;
			}
			if (_dispatcher.CheckAccess())
			{
				AfterBackgroundActionCore(targetRootHwnd, succeeded);
				return;
			}
			try
			{
				_dispatcher.BeginInvoke((Action)(() => AfterBackgroundActionCore(targetRootHwnd, succeeded)), DispatcherPriority.Send);
			}
			catch
			{
			}
		}

		public void Stop()
		{
			if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
			{
				LockSetForegroundWindow(LSFW_UNLOCK);
				return;
			}
			if (_dispatcher.CheckAccess())
			{
				StopCore();
				return;
			}
			try
			{
				_dispatcher.BeginInvoke((Action)StopCore, DispatcherPriority.Send);
			}
			catch
			{
			}
		}

		public void Dispose()
		{
			Stop();
		}

		private void BeforeBackgroundActionCore(IntPtr targetRootHwnd)
		{
			if (!IsWindow(targetRootHwnd))
			{
				ClearPending();
				return;
			}
			if (_guardTimer.IsEnabled)
			{
				EnforceCore();
				StopCore();
			}
			IntPtr appHwnd = _appWindowHandleProvider();
			IntPtr fgBefore = GetForegroundWindow();
			_pendingTargetHwnd = targetRootHwnd;
			_pendingPrevFgHwnd = fgBefore;
			_pendingInputTick = GetLastInputTick();
			_pendingTargetWasAboveApp = appHwnd != IntPtr.Zero && IsWindowAbove(targetRootHwnd, appHwnd);
			_pendingTargetWasAboveFg = fgBefore != IntPtr.Zero && fgBefore != targetRootHwnd && IsWindowAbove(targetRootHwnd, fgBefore);
			if (fgBefore == appHwnd && appHwnd != IntPtr.Zero)
			{
				LockSetForegroundWindow(LSFW_LOCK);
			}
		}

		private void AfterBackgroundActionCore(IntPtr targetRootHwnd, bool succeeded)
		{
			if (!succeeded || _pendingTargetHwnd != targetRootHwnd || _pendingPrevFgHwnd == targetRootHwnd)
			{
				ClearPending();
				if (!_guardTimer.IsEnabled)
				{
					LockSetForegroundWindow(LSFW_UNLOCK);
				}
				return;
			}
			_guardTargetHwnd = _pendingTargetHwnd;
			_guardPrevFgHwnd = _pendingPrevFgHwnd;
			_guardInputTick = _pendingInputTick;
			_guardTargetWasAboveApp = _pendingTargetWasAboveApp;
			_guardTargetWasAboveFg = _pendingTargetWasAboveFg;
			_guardChecksRemaining = 4;
			ClearPending();
			EnforceCore();
			_guardTimer.Start();
		}

		private void GuardTimer_Tick(object sender, EventArgs e)
		{
			if (!EnforceCore() || --_guardChecksRemaining <= 0)
			{
				StopCore();
			}
		}

		private void StopCore()
		{
			_guardTimer.Stop();
			ClearPending();
			_guardTargetHwnd = IntPtr.Zero;
			_guardPrevFgHwnd = IntPtr.Zero;
			_guardChecksRemaining = 0;
			LockSetForegroundWindow(LSFW_UNLOCK);
		}

		private void ClearPending()
		{
			_pendingTargetHwnd = IntPtr.Zero;
			_pendingPrevFgHwnd = IntPtr.Zero;
			_pendingInputTick = 0u;
			_pendingTargetWasAboveApp = false;
			_pendingTargetWasAboveFg = false;
		}

		private bool EnforceCore()
		{
			if (_guardTargetHwnd == IntPtr.Zero || !IsWindow(_guardTargetHwnd))
			{
				return false;
			}
			if (GetLastInputTick() != _guardInputTick)
			{
				return false;
			}
			if (_guardPrevFgHwnd != IntPtr.Zero && _guardPrevFgHwnd != _guardTargetHwnd && IsWindow(_guardPrevFgHwnd) && GetForegroundWindow() == _guardTargetHwnd)
			{
				SetForegroundWindow(_guardPrevFgHwnd);
			}
			IntPtr appHwnd = _appWindowHandleProvider();
			if (appHwnd != IntPtr.Zero && IsWindow(appHwnd) && !IsIconic(appHwnd) && !_guardTargetWasAboveApp && IsWindowVisible(_guardTargetHwnd) && IsWindowAbove(_guardTargetHwnd, appHwnd))
			{
				SetWindowPos(_guardTargetHwnd, appHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
			}
			else if (_guardPrevFgHwnd != IntPtr.Zero && _guardPrevFgHwnd != appHwnd && _guardPrevFgHwnd != _guardTargetHwnd && IsWindow(_guardPrevFgHwnd) && !IsIconic(_guardPrevFgHwnd) && !_guardTargetWasAboveFg && IsWindowVisible(_guardTargetHwnd) && IsWindowAbove(_guardTargetHwnd, _guardPrevFgHwnd))
			{
				SetWindowPos(_guardTargetHwnd, _guardPrevFgHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
			}
			return true;
		}

		private static uint GetLastInputTick()
		{
			LASTINPUTINFO info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
			return GetLastInputInfo(ref info) ? info.dwTime : 0u;
		}

		private static bool IsWindowAbove(IntPtr candidate, IntPtr reference)
		{
			if (candidate == IntPtr.Zero || reference == IntPtr.Zero || candidate == reference)
			{
				return false;
			}
			IntPtr current = GetWindow(reference, GW_HWNDPREV);
			for (int i = 0; i < 1024 && current != IntPtr.Zero; i++)
			{
				if (current == candidate)
				{
					return true;
				}
				current = GetWindow(current, GW_HWNDPREV);
			}
			return false;
		}
	}
}
