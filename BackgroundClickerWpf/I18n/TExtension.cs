using System;
using System.Windows.Data;
using System.Windows.Markup;

namespace BackgroundClicker.Wpf.I18n
{

[MarkupExtensionReturnType(typeof(object))]
public class TExtension : MarkupExtension
{
	[ConstructorArgument("key")]
	public string Key { get; set; }

	public TExtension()
	{
	}

	public TExtension(string key)
	{
		Key = key;
	}

	public override object ProvideValue(IServiceProvider serviceProvider)
	{
		if (string.IsNullOrEmpty(Key))
		{
			return string.Empty;
		}
		return new Binding("[" + Key + "]")
		{
			Source = LocProvider.Instance,
			Mode = BindingMode.OneWay
		}.ProvideValue(serviceProvider);
	}
}
}
