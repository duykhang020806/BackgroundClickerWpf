using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

namespace BackgroundClicker.Wpf.I18n
{

internal static class JsonReader
{
	public static Dictionary<string, string> ReadFlattened(string filePath)
	{
		return ReadFlattened(File.ReadAllBytes(filePath));
	}

	public static Dictionary<string, string> ReadFlattened(Stream stream)
	{
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		return ReadFlattened(memoryStream.ToArray());
	}

	public static Dictionary<string, string> ReadFlattened(byte[] bytes)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (bytes == null || bytes.Length == 0)
		{
			return dictionary;
		}
		using XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(bytes, XmlDictionaryReaderQuotas.Max);
		Flatten(XElement.Load(reader), string.Empty, dictionary);
		return dictionary;
	}

	private static void Flatten(XElement element, string prefix, Dictionary<string, string> map)
	{
		string text = (string)element.Attribute("type");
		if (text == "object")
		{
			foreach (XElement item in element.Elements())
			{
				string text2 = XmlConvert.DecodeName(item.Name.LocalName);
				string prefix2 = ((prefix.Length == 0) ? text2 : (prefix + "." + text2));
				Flatten(item, prefix2, map);
			}
			return;
		}
		if (text == "array")
		{
			int num = 0;
			{
				foreach (XElement item2 in element.Elements())
				{
					Flatten(item2, prefix + "." + num, map);
					num++;
				}
				return;
			}
		}
		if (prefix.Length > 0)
		{
			map[prefix] = element.Value;
		}
	}
}
}
