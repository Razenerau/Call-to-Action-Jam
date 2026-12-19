using System.Collections.Generic;
using System.Globalization;
using System.Text;

// A small JSON reader for the OpenStreetMap answers (Unity's JsonUtility can't read their tag lists).
// Objects come back as Dictionary<string, object>, arrays as List<object>, numbers as double,
// plus string, bool and null.
public static class MiniJson
{
    public static object Parse(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        int i = 0;
        object value = ReadValue(json, ref i);
        return value;
    }

    private static object ReadValue(string s, ref int i)
    {
        SkipSpace(s, ref i);
        if (i >= s.Length) return null;
        char c = s[i];
        switch (c)
        {
            case '{': return ReadObject(s, ref i);
            case '[': return ReadArray(s, ref i);
            case '"': return ReadString(s, ref i);
            case 't': i += 4; return true;
            case 'f': i += 5; return false;
            case 'n': i += 4; return null;
            default: return ReadNumber(s, ref i);
        }
    }

    private static Dictionary<string, object> ReadObject(string s, ref int i)
    {
        var result = new Dictionary<string, object>();
        i++; // {
        while (true)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length) return result;
            if (s[i] == '}') { i++; return result; }
            if (s[i] == ',') { i++; continue; }
            string key = ReadString(s, ref i);
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ':') i++;
            result[key] = ReadValue(s, ref i);
        }
    }

    private static List<object> ReadArray(string s, ref int i)
    {
        var result = new List<object>();
        i++; // [
        while (true)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length) return result;
            if (s[i] == ']') { i++; return result; }
            if (s[i] == ',') { i++; continue; }
            result.Add(ReadValue(s, ref i));
        }
    }

    private static string ReadString(string s, ref int i)
    {
        var sb = new StringBuilder();
        i++; // opening quote
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"') break;
            if (c != '\\' || i >= s.Length) { sb.Append(c); continue; }
            char e = s[i++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u':
                    if (i + 4 <= s.Length && int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                        sb.Append((char)code);
                    i += 4;
                    break;
                default: sb.Append(e); break;
            }
        }
        return sb.ToString();
    }

    private static object ReadNumber(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        if (i == start) { i++; return null; } // unexpected character: skip it
        double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
        return d;
    }

    private static void SkipSpace(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
    }
}
