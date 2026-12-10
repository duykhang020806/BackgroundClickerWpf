using System;
using System.ComponentModel;

namespace BackgroundClicker.Wpf.I18n
{

public sealed class LocProvider : INotifyPropertyChanged
{
	private static readonly LocProvider _instance = new LocProvider();

	public static LocProvider Instance => _instance;

	public string this[string key] => Loc.T(key);

	public event PropertyChangedEventHandler PropertyChanged;

	private LocProvider()
	{
		Loc.LanguageChanged += OnLanguageChanged;
	}

	private void OnLanguageChanged(object sender, EventArgs e)
	{
		this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
	}
}
}
