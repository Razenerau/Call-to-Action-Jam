using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using System.Security.Cryptography;
using System.Globalization;
using System;

public class Adding : MonoBehaviour
{
    // Store your main currency as BigDouble
    public BigDouble cookies = 0;
    public BigDouble cookiesPerClick = 1;
    public BigDouble cookiesPerSecond = 0;

    public TextMeshProUGUI cookieText;

    void Update()
    {
        // Add cookies every frame
        cookies += cookiesPerSecond * Time.deltaTime;

        // Update UI Text
        cookieText.text = FormatBytes(cookies);
    }

    public void OnCookieClicked()
    {
        cookies += cookiesPerClick;
    }

    // Custom formatting helper
    private string FormatCookies(BigDouble number)
    {
        // BigDouble comes with built-in scientific/engineering format methods!
        if (number < 1000)
            return number.ToString("F0"); // Shows exact number up to 999

        // Format as scientific notation (e.g., 1.23e45) or engineering notation
        return number.ToString("0.00e0");
    }

    private static readonly string[] Suffixes = new string[]
    {
        //"Bits", "Bytes", 
        "Bytes", "KB", "MB", "GB",
        "TB", "PB", "EB", "ZB",
        "YB", "BB", "GeB", "SB",
        "PiB", "AB", "KrB", "AB",
        "PeB", "BB"
    };

    private static readonly string[] OldSuffixes = new string[]
    {
        //"Bits", "Bytes", 
        "Bytes", "Kilobytes", "Megabytes", "Gigabytes",
        "Terabytes", "Petabytes", "Exabytes", "Zettabytes",
        "Yottabytes", "Brontobytes", "Geopbytes", "Saganbytes",
        "Pijabytes", "Alphabytes", "Kryatbytes", "Amosbytes",
        "Pectrolbytes", "Bolgerbytes"
    };

    public static string Format(BigDouble value)
    {
        if (value < 1000) return value.ToString("F0");

        // Calculate the exponent (power of 10)
        double exponent = value.Exponent;

        // Find which suffix index to use (every 3 powers of 10)
        int suffixIndex = (int)(exponent / 3);

        if (suffixIndex < Suffixes.Length)
        {
            // Normalize the mantissa/coefficient to be between 1 and 1000
            double mantissa = value.Mantissa * System.Math.Pow(10, exponent % 3);
            return $"{mantissa:F2} {Suffixes[suffixIndex]}";
        }

        // Fallback to standard exponential for numbers beyond your array (e.g., 1.23e45)
        return value.ToString("E", CultureInfo.InvariantCulture);
    }

    public static string FormatBytes(BigDouble bytes, bool byteFraction = true)
    {
        if (bytes == 0) return "0 Bits";
        if (bytes < 1) return (bytes * 8).ToString("F0") + " Bits";
        if (bytes < 1024)
        {
            if (byteFraction) 
                return $"{bytes:F2} Bytes";

            else
                return $"{bytes:F0} Bytes";
        }


        // Calculate how many powers of 1024 fit into the value
        // log1024(x) = log10(x) / log10(1024)
        double log1024 = BigDouble.Log10(bytes) / Math.Log10(1024);
        int index = (int)Math.Floor(log1024);

        // Cap to the highest suffix in our array
        int suffixIndex = Math.Min(index, Suffixes.Length - 1);

        // Divide bytes by 1024^suffixIndex to get the scaled value
        BigDouble scaledValue = bytes / BigDouble.Pow(1024, suffixIndex);

        return $"{scaledValue:F2} {Suffixes[suffixIndex]}";
    }

    public static string FormatBytesTitle(BigDouble bytes, bool byteFraction = true)
    {
        if (bytes == 0) return "0 Bits";
        if (bytes < 1) return (bytes * 8).ToString("F0") + " Bits";
        if (bytes < 1024)
        {
            if (byteFraction)
                return $"{bytes:F2} Bytes";

            else
                return $"{bytes:F0} Bytes";
        }


        // Calculate how many powers of 1024 fit into the value
        // log1024(x) = log10(x) / log10(1024)
        double log1024 = BigDouble.Log10(bytes) / Math.Log10(1024);
        int index = (int)Math.Floor(log1024);

        // Cap to the highest suffix in our array
        int suffixIndex = Math.Min(index, OldSuffixes.Length - 1);

        // Divide bytes by 1024^suffixIndex to get the scaled value
        BigDouble scaledValue = bytes / BigDouble.Pow(1024, suffixIndex);

        return $"{scaledValue:F2} {OldSuffixes[suffixIndex]}";
    }
}
