using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace BackgroundClicker.Wpf.I18n
{

public static class Loc
{
	public const string FallbackCode = "en";

	private const string LangFolderName = "Lang";

	private static readonly List<Language> _languages = new List<Language>();

	private static Language _current;

	private static Language _fallback;

	private static bool _initialized;

	public static ReadOnlyCollection<Language> Available => _languages.AsReadOnly();

	public static Language Current => _current;

	public static string CurrentCode
	{
		get
		{
			if (_current == null)
			{
				return "en";
			}
			return _current.Code;
		}
	}

	public static string LanguageFolder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Lang");

	public static event EventHandler LanguageChanged;

	public static void Initialize(string preferredCode)
	{
		if (!_initialized)
		{
			LoadAll();
			_initialized = true;
		}
		_fallback = FindByCode("en") ?? _languages.FirstOrDefault();
		_current = FindByCode(preferredCode) ?? FindByCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? _fallback;
	}

	private static void LoadAll()
	{
		_languages.Clear();
		LoadEmbedded();
		LoadFromDisk();
		_languages.Sort(delegate(Language a, Language b)
		{
			bool flag = string.Equals(a.Code, "en", StringComparison.OrdinalIgnoreCase);
			bool flag2 = string.Equals(b.Code, "en", StringComparison.OrdinalIgnoreCase);
			return (flag != flag2) ? ((!flag) ? 1 : (-1)) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
		});
	}

	private static void LoadEmbedded()
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string[] manifestResourceNames = executingAssembly.GetManifestResourceNames();
		foreach (string text in manifestResourceNames)
		{
			if (text.IndexOf(".Lang.", StringComparison.OrdinalIgnoreCase) < 0 || !text.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				using Stream stream = executingAssembly.GetManifestResourceStream(text);
				if (stream != null)
				{
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(text);
					Language language = Build(JsonReader.ReadFlattened(stream), fileNameWithoutExtension, null);
					if (language != null)
					{
						Add(language);
					}
				}
			}
			catch
			{
			}
		}
	}

	private static void LoadFromDisk()
	{
		string languageFolder = LanguageFolder;
		if (!Directory.Exists(languageFolder))
		{
			return;
		}
		string[] files;
		try
		{
			files = Directory.GetFiles(languageFolder, "*.json");
		}
		catch
		{
			return;
		}
		string[] array = files;
		for (int i = 0; i < array.Length; i++)
		{
			Language language = TryLoad(array[i]);
			if (language != null)
			{
				Add(language);
			}
		}
	}

	private static void Add(Language lang)
	{
		int num = _languages.FindIndex((Language l) => string.Equals(l.Code, lang.Code, StringComparison.OrdinalIgnoreCase));
		if (num >= 0)
		{
			_languages[num] = lang;
		}
		else
		{
			_languages.Add(lang);
		}
	}

	private static Language Build(Dictionary<string, string> strings, string fallbackCode, string filePath)
	{
		if (strings == null || strings.Count == 0)
		{
			return null;
		}
		if (!strings.TryGetValue("_meta.code", out var value) || string.IsNullOrEmpty(value))
		{
			value = fallbackCode;
		}
		if (string.IsNullOrEmpty(value))
		{
			return null;
		}
		if (!strings.TryGetValue("_meta.name", out var value2) || string.IsNullOrEmpty(value2))
		{
			value2 = value.ToUpperInvariant();
		}
		return new Language
		{
			Code = value.Trim(),
			Name = value2.Trim(),
			FilePath = filePath,
			Strings = strings
		};
	}

	private static Language TryLoad(string file)
	{
		try
		{
			return Build(JsonReader.ReadFlattened(file), Path.GetFileNameWithoutExtension(file), file);
		}
		catch
		{
			return null;
		}
	}

	private static Language FindByCode(string code)
	{
		if (string.IsNullOrEmpty(code))
		{
			return null;
		}
		return _languages.FirstOrDefault((Language l) => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));
	}

	public static bool SetLanguage(string code)
	{
		Language language = FindByCode(code);
		if (language == null)
		{
			return false;
		}
		return SetLanguage(language);
	}

	public static bool SetLanguage(Language lang)
	{
		if (lang == null || lang == _current)
		{
			return false;
		}
		_current = lang;
		Loc.LanguageChanged?.Invoke(null, EventArgs.Empty);
		return true;
	}

	public static string T(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return string.Empty;
		}
		if (_current != null && _current.Strings.TryGetValue(key, out var value) && value != null)
		{
			return value;
		}
		if (_fallback != null && _fallback.Strings.TryGetValue(key, out value) && value != null)
		{
			return value;
		}
		return key;
	}

	public static string T(string key, params object[] args)
	{
		string text = T(key);
		if (args == null || args.Length == 0)
		{
			return text;
		}
		try
		{
			return string.Format(text, args);
		}
		catch (FormatException)
		{
			return text;
		}
	}
}
}
