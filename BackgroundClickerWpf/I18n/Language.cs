using System.Collections.Generic;

namespace BackgroundClicker.Wpf.I18n
{

public sealed class Language
{
	public string Code { get; set; }

	public string Name { get; set; }

	public string FilePath { get; set; }

	public Dictionary<string, string> Strings { get; set; }

	public override string ToString()
	{
		return Name;
	}
}
}
