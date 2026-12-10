using System;
using System.IO;
using System.Xml.Serialization;

namespace BackgroundClicker.Wpf
{

[Serializable]
public class AppSettings
{
	private const string FolderName = "BackgroundClickerWpf";

	private const string FileName = "settings.xml";

	public string LanguageCode { get; set; }

	public int SelectedMode { get; set; }

	public string WindowTitle { get; set; } = string.Empty;

	public int X { get; set; }

	public int Y { get; set; }

	public double IntervalSeconds { get; set; } = 1.0;

	public bool AutoRepeat { get; set; }

	public string RepeatCount { get; set; } = "0";

	public static string GetSettingsFilePath()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);
		try
		{
			if (!Directory.Exists(text))
			{
				Directory.CreateDirectory(text);
			}
		}
		catch
		{
			text = AppDomain.CurrentDomain.BaseDirectory;
		}
		return Path.Combine(text, FileName);
	}

	public static AppSettings Load()
	{
		string settingsFilePath = GetSettingsFilePath();
		try
		{
			if (File.Exists(settingsFilePath))
			{
				using FileStream stream = File.OpenRead(settingsFilePath);
				if (new XmlSerializer(typeof(AppSettings)).Deserialize(stream) is AppSettings result)
				{
					return result;
				}
			}
		}
		catch
		{
		}
		return new AppSettings();
	}

	public void Save()
	{
		try
		{
			using FileStream stream = File.Create(GetSettingsFilePath());
			new XmlSerializer(typeof(AppSettings)).Serialize(stream, this);
		}
		catch
		{
		}
	}
}
}
