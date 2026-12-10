using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace BackgroundClicker.Wpf
{
	[Serializable]
	public class MacroProfileEntry
	{
		public string Id { get; set; } = string.Empty;

		public string Name { get; set; } = string.Empty;

		public string FileName { get; set; } = string.Empty;

		public double DurationSeconds { get; set; }

		[XmlIgnore]
		public string DurationLabel => DurationSeconds > 0.0
			? DurationSeconds.ToString("0.0", CultureInfo.CurrentCulture) + "s"
			: "0.0s";
	}

	[Serializable]
	public class MacroProfileModeData
	{
		public string SelectedProfileId { get; set; } = string.Empty;

		public List<MacroProfileEntry> Profiles { get; set; } = new List<MacroProfileEntry>();
	}

	[Serializable]
	public class MacroProfileStoreData
	{
		public MacroProfileModeData Background { get; set; } = new MacroProfileModeData();

		public MacroProfileModeData FullFocus { get; set; } = new MacroProfileModeData();
	}

	/// <summary>
	/// Persists named macro profiles and active selection per record mode across app launches.
	/// </summary>
	internal sealed class MacroProfileManager
	{
		private const string IndexFileName = "profiles.xml";

		private const string ProfilesFolderName = "Profiles";

		private readonly string _baseDir;

		private readonly string _profilesDir;

		private readonly string _indexPath;

		private MacroProfileStoreData _store = new MacroProfileStoreData();

		public MacroProfileManager(string baseDir)
		{
			_baseDir = string.IsNullOrWhiteSpace(baseDir) ? AppDomain.CurrentDomain.BaseDirectory : baseDir;
			_profilesDir = Path.Combine(_baseDir, ProfilesFolderName);
			_indexPath = Path.Combine(_baseDir, IndexFileName);
		}

		public void Load(string legacyBgPath, string legacyFullPath, string defaultNameFormat)
		{
			bool loadedExisting = TryLoadIndex(out var loaded);
			_store = loaded ?? new MacroProfileStoreData();
			_store.Background ??= new MacroProfileModeData();
			_store.FullFocus ??= new MacroProfileModeData();
			_store.Background.Profiles ??= new List<MacroProfileEntry>();
			_store.FullFocus.Profiles ??= new List<MacroProfileEntry>();

			bool dirty = false;
			if (!loadedExisting)
			{
				dirty |= MigrateLegacyMacro(isFullFocus: false, legacyBgPath, defaultNameFormat);
				dirty |= MigrateLegacyMacro(isFullFocus: true, legacyFullPath, defaultNameFormat);
			}
			dirty |= EnsureModeHasValidProfile(isFullFocus: false, defaultNameFormat);
			dirty |= EnsureModeHasValidProfile(isFullFocus: true, defaultNameFormat);

			if (dirty || !loadedExisting)
			{
				Save();
			}
		}

		public MacroProfileModeData GetModeData(bool isFullFocus)
		{
			return isFullFocus ? _store.FullFocus : _store.Background;
		}

		public IReadOnlyList<MacroProfileEntry> GetProfiles(bool isFullFocus)
		{
			return GetModeData(isFullFocus).Profiles;
		}

		public MacroProfileEntry GetSelectedProfile(bool isFullFocus)
		{
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			MacroProfileEntry match = modeData.Profiles.FirstOrDefault(p => string.Equals(p.Id, modeData.SelectedProfileId, StringComparison.Ordinal));
			if (match != null)
			{
				return match;
			}
			return modeData.Profiles.FirstOrDefault();
		}

		public string GetProfileFilePath(MacroProfileEntry entry)
		{
			if (entry == null || string.IsNullOrWhiteSpace(entry.FileName))
			{
				return string.Empty;
			}
			return Path.Combine(_profilesDir, entry.FileName);
		}

		public MacroProfileEntry CreateProfile(bool isFullFocus, string defaultNameFormat)
		{
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			MacroProfileEntry entry = CreateEntry(GenerateNextName(modeData.Profiles, defaultNameFormat));
			modeData.Profiles.Add(entry);
			modeData.SelectedProfileId = entry.Id;
			Save();
			return entry;
		}

		public bool SelectProfile(bool isFullFocus, string profileId)
		{
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			MacroProfileEntry match = modeData.Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
			if (match == null)
			{
				return false;
			}
			if (!string.Equals(modeData.SelectedProfileId, match.Id, StringComparison.Ordinal))
			{
				modeData.SelectedProfileId = match.Id;
				Save();
			}
			return true;
		}

		public bool RenameProfile(bool isFullFocus, string profileId, string newName)
		{
			string trimmed = (newName ?? string.Empty).Trim();
			if (string.IsNullOrEmpty(trimmed))
			{
				return false;
			}
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			MacroProfileEntry match = modeData.Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
			if (match == null)
			{
				return false;
			}
			match.Name = trimmed;
			Save();
			return true;
		}

		public bool UpdateProfileDuration(bool isFullFocus, string profileId, double durationSeconds)
		{
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			MacroProfileEntry match = modeData.Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
			if (match == null)
			{
				return false;
			}
			match.DurationSeconds = Math.Max(0.0, durationSeconds);
			Save();
			return true;
		}

		public MacroProfileEntry DeleteProfile(bool isFullFocus, string profileId, out string deletedName)
		{
			deletedName = string.Empty;
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			int idx = modeData.Profiles.FindIndex(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
			if (idx < 0)
			{
				return GetSelectedProfile(isFullFocus);
			}
			MacroProfileEntry removed = modeData.Profiles[idx];
			deletedName = removed.Name;
			TryDeleteFile(GetProfileFilePath(removed));
			modeData.Profiles.RemoveAt(idx);

			if (modeData.Profiles.Count == 0)
			{
				modeData.SelectedProfileId = string.Empty;
			}
			else if (string.Equals(modeData.SelectedProfileId, removed.Id, StringComparison.Ordinal))
			{
				int nextIdx = Math.Min(idx, modeData.Profiles.Count - 1);
				modeData.SelectedProfileId = modeData.Profiles[nextIdx].Id;
			}
			Save();
			return GetSelectedProfile(isFullFocus);
		}

		public void Save()
		{
			try
			{
				if (!Directory.Exists(_baseDir))
				{
					Directory.CreateDirectory(_baseDir);
				}
				string tempPath = _indexPath + ".tmp";
				using (FileStream fs = File.Create(tempPath))
				{
					new XmlSerializer(typeof(MacroProfileStoreData)).Serialize(fs, _store);
				}
				if (File.Exists(_indexPath))
				{
					File.Copy(tempPath, _indexPath, overwrite: true);
					File.Delete(tempPath);
				}
				else
				{
					File.Move(tempPath, _indexPath);
				}
			}
			catch
			{
			}
		}

		private bool TryLoadIndex(out MacroProfileStoreData data)
		{
			data = null;
			try
			{
				if (!File.Exists(_indexPath))
				{
					return false;
				}
				using FileStream fs = File.OpenRead(_indexPath);
				data = new XmlSerializer(typeof(MacroProfileStoreData)).Deserialize(fs) as MacroProfileStoreData;
				return data != null;
			}
			catch
			{
				data = null;
				return false;
			}
		}

		private bool MigrateLegacyMacro(bool isFullFocus, string legacyPath, string defaultNameFormat)
		{
			if (string.IsNullOrWhiteSpace(legacyPath) || !File.Exists(legacyPath))
			{
				return false;
			}
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			MacroProfileEntry entry = CreateEntry(GenerateNextName(modeData.Profiles, defaultNameFormat));
			string destPath = GetProfileFilePath(entry);
			try
			{
				if (!Directory.Exists(_profilesDir))
				{
					Directory.CreateDirectory(_profilesDir);
				}
				File.Copy(legacyPath, destPath, overwrite: true);
				entry.DurationSeconds = ReadDurationFromMacroFile(destPath);
				modeData.Profiles.Add(entry);
				modeData.SelectedProfileId = entry.Id;
				return true;
			}
			catch
			{
				return false;
			}
		}

		private bool EnsureModeHasValidProfile(bool isFullFocus, string defaultNameFormat)
		{
			MacroProfileModeData modeData = GetModeData(isFullFocus);
			bool changed = false;
			for (int i = modeData.Profiles.Count - 1; i >= 0; i--)
			{
				MacroProfileEntry entry = modeData.Profiles[i];
				if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
				{
					modeData.Profiles.RemoveAt(i);
					changed = true;
					continue;
				}
				if (string.IsNullOrWhiteSpace(entry.Name))
				{
					entry.Name = GenerateNextName(modeData.Profiles, defaultNameFormat);
					changed = true;
				}
				if (string.IsNullOrWhiteSpace(entry.FileName))
				{
					entry.FileName = entry.Id + ".xml";
					changed = true;
				}
				string filePath = GetProfileFilePath(entry);
				if (!File.Exists(filePath))
				{
					modeData.Profiles.RemoveAt(i);
					changed = true;
					continue;
				}
				if (entry.DurationSeconds <= 0.0)
				{
					double readSec = ReadDurationFromMacroFile(filePath);
					if (readSec > 0.0)
					{
						entry.DurationSeconds = readSec;
						changed = true;
					}
				}
			}
			if (modeData.Profiles.Count == 0)
			{
				if (!string.IsNullOrEmpty(modeData.SelectedProfileId))
				{
					modeData.SelectedProfileId = string.Empty;
					changed = true;
				}
			}
			else if (!modeData.Profiles.Any(p => string.Equals(p.Id, modeData.SelectedProfileId, StringComparison.Ordinal)))
			{
				modeData.SelectedProfileId = modeData.Profiles[0].Id;
				changed = true;
			}
			return changed;
		}

		private static double ReadDurationFromMacroFile(string filePath)
		{
			try
			{
				if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
				{
					return 0.0;
				}
				using FileStream fs = File.OpenRead(filePath);
				if (new XmlSerializer(typeof(MouseMacroRecorder.MacroRecordingData)).Deserialize(fs) is MouseMacroRecorder.MacroRecordingData data)
				{
					if (data.TotalDurationTimeSpanTicks > 0)
					{
						return data.TotalDurationTimeSpanTicks / 10000000.0;
					}
					if (data.Events != null && data.Events.Count > 0)
					{
						long first = data.Events[0].OffsetTimeSpanTicks;
						long last = data.Events[data.Events.Count - 1].OffsetTimeSpanTicks;
						return Math.Max(0.0, (last - first) / 10000000.0);
					}
				}
			}
			catch
			{
			}
			return 0.0;
		}

		private static MacroProfileEntry CreateEntry(string name)
		{
			string id = Guid.NewGuid().ToString("N");
			return new MacroProfileEntry
			{
				Id = id,
				Name = name,
				FileName = id + ".xml"
			};
		}

		private static string GenerateNextName(IEnumerable<MacroProfileEntry> existing, string defaultNameFormat)
		{
			HashSet<string> used = new HashSet<string>(
				existing.Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name)).Select(p => p.Name.Trim()),
				StringComparer.OrdinalIgnoreCase);
			string format = string.IsNullOrWhiteSpace(defaultNameFormat) ? "Profile {0}" : defaultNameFormat;
			for (int i = 1; i < 10000; i++)
			{
				string candidate;
				try
				{
					candidate = string.Format(format, i);
				}
				catch (FormatException)
				{
					candidate = "Profile " + i;
				}
				if (!used.Contains(candidate))
				{
					return candidate;
				}
			}
			return "Profile " + DateTime.Now.Ticks;
		}

		private static void TryDeleteFile(string path)
		{
			try
			{
				if (!string.IsNullOrEmpty(path) && File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch
			{
			}
		}
	}
}
