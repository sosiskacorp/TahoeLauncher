using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using IOPath = System.IO.Path;

using System.Data.OleDb;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

namespace MacOSTahoe
{
    public partial class SpotlightWindow : Window, IThemeRefreshable
    {
        private SpotlightResultItem TryBuildMathResult(string query)
        {
            string expr = query.Replace(',', '.').Trim();
            if (!Regex.IsMatch(expr, @"^[0-9\s\+\-\*/%\(\)\.]+$") ||
                !Regex.IsMatch(expr, @"[\d\)]\s*[\+\-\*/%]") ||
                !Regex.IsMatch(expr, @"[\+\-\*/%]\s*[\(\-\+]?\s*\d"))
            {
                return null;
            }

            try
            {
                using (System.Data.DataTable dt = new System.Data.DataTable())
                {
                    object val = dt.Compute(expr, "");
                    if (val != null && !(val is DBNull))
                    {
                        double num = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                        if (!double.IsNaN(num) && !double.IsInfinity(num))
                        {
                            string resStr = num.ToString("G12", CultureInfo.InvariantCulture);
                            return new SpotlightResultItem
                            {
                                Title = query + " = " + resStr,
                                Subtitle = "Нажмите Enter, чтобы скопировать результат",
                                Badge = "Калькулятор",
                                Category = "Вычисления",
                                SfIconName = "calculator",
                                Icon = GetShellIcon("calculator.png"),
                                HeroValue = "= " + resStr,
                                HeroCaption = query,
                                PrimaryActionLabel = "Копировать (Enter)",
                                ExtraDetail = "Результат вычисления готов к вставке",
                                OnExecute = delegate
                                {
                                    ClipboardUtil.CopyTextSafe(resStr);
                                    if (ShellController.Instance != null)
                                    {
                                        ShellController.Instance.ShowOsd("calculator", "Скопировано: " + resStr, -1.0);
                                    }
                                }
                            };
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private SpotlightResultItem TryBuildColorResult(string query)
        {
            Color parsed;
            if (!TryParseColor(query, out parsed)) return null;

            string hex = parsed.A == 255
                ? string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", parsed.R, parsed.G, parsed.B)
                : string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", parsed.A, parsed.R, parsed.G, parsed.B);
            string rgbText = string.Format(CultureInfo.InvariantCulture, "rgb({0}, {1}, {2})", parsed.R, parsed.G, parsed.B);
            string hslText = FormatHsl(parsed);

            return new SpotlightResultItem
            {
                Title = hex,
                Subtitle = rgbText + " • Enter — скопировать HEX",
                Badge = "Цвет",
                Category = "Палитра цветов",
                SfIconName = "palette",
                HasColorSwatch = true,
                SwatchColor = parsed,
                ExtraDetail = rgbText + "\n" + hslText,
                PrimaryActionLabel = "Копировать (Enter)",
                SecondaryActionLabel = "Копировать RGB",
                OnExecute = delegate
                {
                    ClipboardUtil.CopyTextSafe(hex);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("palette", "HEX скопирован: " + hex, -1.0);
                    }
                },
                OnSecondaryAction = delegate
                {
                    ClipboardUtil.CopyTextSafe(rgbText);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("palette", "RGB скопирован: " + rgbText, -1.0);
                    }
                }
            };
        }

        private static bool TryParseColor(string raw, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();

            Match hexMatch = Regex.Match(s, @"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$");
            if (hexMatch.Success)
            {
                string h = hexMatch.Groups[1].Value;
                if (h.Length == 3)
                {
                    byte r = (byte)(Convert.ToByte(h.Substring(0, 1), 16) * 17);
                    byte g = (byte)(Convert.ToByte(h.Substring(1, 1), 16) * 17);
                    byte b = (byte)(Convert.ToByte(h.Substring(2, 1), 16) * 17);
                    color = Color.FromRgb(r, g, b);
                    return true;
                }
                if (h.Length == 6)
                {
                    byte r = Convert.ToByte(h.Substring(0, 2), 16);
                    byte g = Convert.ToByte(h.Substring(2, 2), 16);
                    byte b = Convert.ToByte(h.Substring(4, 2), 16);
                    color = Color.FromRgb(r, g, b);
                    return true;
                }
                if (h.Length == 8)
                {
                    byte a = Convert.ToByte(h.Substring(0, 2), 16);
                    byte r = Convert.ToByte(h.Substring(2, 2), 16);
                    byte g = Convert.ToByte(h.Substring(4, 2), 16);
                    byte b = Convert.ToByte(h.Substring(6, 2), 16);
                    color = Color.FromArgb(a, r, g, b);
                    return true;
                }
            }

            Match rgbFunc = Regex.Match(s, @"^rgb\s*\(\s*(\d{1,3})\s*[,;\s]\s*(\d{1,3})\s*[,;\s]\s*(\d{1,3})\s*\)$", RegexOptions.IgnoreCase);
            if (!rgbFunc.Success)
            {
                rgbFunc = Regex.Match(s, @"^(\d{1,3})\s*[,;]\s*(\d{1,3})\s*[,;]\s*(\d{1,3})$");
            }

            if (rgbFunc.Success)
            {
                int r, g, b;
                if (int.TryParse(rgbFunc.Groups[1].Value, out r) &&
                    int.TryParse(rgbFunc.Groups[2].Value, out g) &&
                    int.TryParse(rgbFunc.Groups[3].Value, out b) &&
                    r >= 0 && r <= 255 && g >= 0 && g <= 255 && b >= 0 && b <= 255)
                {
                    color = Color.FromRgb((byte)r, (byte)g, (byte)b);
                    return true;
                }
            }

            return false;
        }

        private static string FormatHsl(Color c)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2.0;
            double h = 0.0;
            double s = 0.0;

            if (max != min)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6.0 : 0.0);
                else if (max == g) h = (b - r) / d + 2.0;
                else h = (r - g) / d + 4.0;
                h /= 6.0;
            }

            return string.Format(CultureInfo.InvariantCulture,
                "hsl({0}°, {1}%, {2}%)",
                (int)Math.Round(h * 360.0),
                (int)Math.Round(s * 100.0),
                (int)Math.Round(l * 100.0));
        }

        private SpotlightResultItem TryBuildUnitResult(string query)
        {
            Match m = Regex.Match(
                query,
                @"^\s*([-+]?\d+(?:[.,]\d+)?)\s*([a-zA-Zа-яА-ЯёЁ°]+)(?:(?:\s+(?:to|in|as|в)\s+|\s*(?:->|=)\s*|\s+)([a-zA-Zа-яА-ЯёЁ°]+))?\s*$",
                RegexOptions.IgnoreCase);
            if (!m.Success) return null;

            double inputVal;
            string numStr = m.Groups[1].Value.Replace(',', '.');
            if (!double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out inputVal))
            {
                return null;
            }

            string fromUnit = NormalizeUnit(m.Groups[2].Value);
            if (string.IsNullOrEmpty(fromUnit)) return null;

            string toUnit = m.Groups[3].Success ? NormalizeUnit(m.Groups[3].Value) : GetDefaultPairedUnit(fromUnit);
            if (string.IsNullOrEmpty(toUnit) || string.Equals(fromUnit, toUnit, StringComparison.Ordinal))
            {
                return null;
            }

            double converted;
            string formulaNote;
            if (!TryConvertUnitValues(inputVal, fromUnit, toUnit, out converted, out formulaNote))
            {
                return null;
            }

            string inLabel = GetUnitDisplayLabel(fromUnit);
            string outLabel = GetUnitDisplayLabel(toUnit);
            string inFormatted = FormatNumber(inputVal);
            string outFormatted = FormatNumber(converted);
            string fullResult = outFormatted + " " + outLabel;

            return new SpotlightResultItem
            {
                Title = inFormatted + " " + inLabel + " = " + fullResult,
                Subtitle = formulaNote + " • Enter — скопировать",
                Badge = "Конвертер",
                Category = "Конвертация величин",
                SfIconName = "info",
                HeroValue = fullResult,
                HeroCaption = inFormatted + " " + inLabel,
                ExtraDetail = formulaNote,
                PrimaryActionLabel = "Копировать (Enter)",
                SecondaryActionLabel = "Копировать с ед.",
                OnExecute = delegate
                {
                    ClipboardUtil.CopyTextSafe(outFormatted);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("info", "Скопировано: " + fullResult, -1.0);
                    }
                },
                OnSecondaryAction = delegate
                {
                    ClipboardUtil.CopyTextSafe(fullResult);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("info", "Скопировано: " + fullResult, -1.0);
                    }
                }
            };
        }

        private static string NormalizeUnit(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string u = raw.Trim().ToLowerInvariant().Replace("°", "");
            if (u == "km" || u == "км" || u == "kilometer" || u == "kilometers" || u == "километр" || u == "километра" || u == "километров") return "km";
            if (u == "mi" || u == "mile" || u == "miles" || u == "миля" || u == "мили" || u == "миль" || u == "мил") return "mi";
            if (u == "kg" || u == "кг" || u == "kilogram" || u == "kilograms" || u == "килограмм" || u == "килограмма" || u == "килограммов") return "kg";
            if (u == "lb" || u == "lbs" || u == "pound" || u == "pounds" || u == "фунт" || u == "фунта" || u == "фунтов") return "lb";
            if (u == "c" || u == "celsius" || u == "цельсий" || u == "цельсия" || u == "с") return "c";
            if (u == "f" || u == "fahrenheit" || u == "фаренгейт" || u == "фаренгейта" || u == "ф") return "f";
            if (u == "cm" || u == "см" || u == "centimeter" || u == "centimeters" || u == "сантиметр" || u == "сантиметра" || u == "сантиметров") return "cm";
            if (u == "in" || u == "inch" || u == "inches" || u == "дюйм" || u == "дюйма" || u == "дюймов") return "in";
            if (u == "gb" || u == "гб" || u == "gigabyte" || u == "gigabytes" || u == "гигабайт" || u == "гигабайта" || u == "гигабайтов") return "gb";
            if (u == "mb" || u == "мб" || u == "megabyte" || u == "megabytes" || u == "мегабайт" || u == "мегабайта" || u == "мегабайтов") return "mb";
            if (u == "kb" || u == "кб" || u == "kilobyte" || u == "килобайт") return "kb";
            if (u == "tb" || u == "тб" || u == "terabyte" || u == "терабайт") return "tb";
            if (u == "kmh" || u == "km/h" || u == "км/ч" || u == "кмч") return "kmh";
            if (u == "mph" || u == "миль/ч") return "mph";
            if (u == "ms" || u == "m/s" || u == "м/с") return "ms";
            if (u == "m2" || u == "м2" || u == "sqm") return "m2";
            if (u == "ft2" || u == "sqft") return "ft2";
            if (u == "s" || u == "sec" || u == "сек") return "s";
            if (u == "min" || u == "мин") return "min";
            if (u == "h" || u == "hr" || u == "hrs" || u == "ч" || u == "час") return "h";
            if (u == "d" || u == "day" || u == "days" || u == "д" || u == "дн" || u == "день") return "d";
            return null;
        }

        private static string GetDefaultPairedUnit(string fromUnit)
        {
            if (fromUnit == "km") return "mi";
            if (fromUnit == "mi") return "km";
            if (fromUnit == "kg") return "lb";
            if (fromUnit == "lb") return "kg";
            if (fromUnit == "c") return "f";
            if (fromUnit == "f") return "c";
            if (fromUnit == "cm") return "in";
            if (fromUnit == "in") return "cm";
            if (fromUnit == "gb") return "mb";
            if (fromUnit == "mb") return "gb";
            if (fromUnit == "kb") return "mb";
            if (fromUnit == "tb") return "gb";
            if (fromUnit == "kmh") return "mph";
            if (fromUnit == "mph") return "kmh";
            if (fromUnit == "ms") return "kmh";
            if (fromUnit == "m2") return "ft2";
            if (fromUnit == "ft2") return "m2";
            if (fromUnit == "h") return "min";
            if (fromUnit == "d") return "h";
            if (fromUnit == "min") return "s";
            if (fromUnit == "s") return "min";
            return null;
        }

        private static bool TryConvertUnitValues(double value, string fromUnit, string toUnit, out double result, out string note)
        {
            result = 0.0;
            note = "";
            if (fromUnit == "km" && toUnit == "mi")
            {
                result = value * 0.62137119223733;
                note = "1 км ≈ 0.6214 миль";
                return true;
            }
            if (fromUnit == "mi" && toUnit == "km")
            {
                result = value * 1.609344;
                note = "1 миля = 1.6093 км";
                return true;
            }
            if (fromUnit == "kg" && toUnit == "lb")
            {
                result = value * 2.20462262185;
                note = "1 кг ≈ 2.2046 фунтов";
                return true;
            }
            if (fromUnit == "lb" && toUnit == "kg")
            {
                result = value * 0.45359237;
                note = "1 фунт ≈ 0.4536 кг";
                return true;
            }
            if (fromUnit == "c" && toUnit == "f")
            {
                result = value * 9.0 / 5.0 + 32.0;
                note = "°F = °C × 9/5 + 32";
                return true;
            }
            if (fromUnit == "f" && toUnit == "c")
            {
                result = (value - 32.0) * 5.0 / 9.0;
                note = "°C = (°F − 32) × 5/9";
                return true;
            }
            if (fromUnit == "cm" && toUnit == "in")
            {
                result = value / 2.54;
                note = "1 дюйм = 2.54 см";
                return true;
            }
            if (fromUnit == "in" && toUnit == "cm")
            {
                result = value * 2.54;
                note = "1 дюйм = 2.54 см";
                return true;
            }
            if (fromUnit == "gb" && toUnit == "mb")
            {
                result = value * 1024.0;
                note = "1 ГБ = 1024 МБ (" + FormatNumber(value * 1000.0) + " МБ дес.)";
                return true;
            }
            if (fromUnit == "mb" && toUnit == "gb")
            {
                result = value / 1024.0;
                note = "1024 МБ = 1 ГБ (" + FormatNumber(value / 1000.0) + " ГБ дес.)";
                return true;
            }
            if (fromUnit == "kb" && toUnit == "mb") { result = value / 1024.0; note = "1024 КБ = 1 МБ"; return true; }
            if (fromUnit == "tb" && toUnit == "gb") { result = value * 1024.0; note = "1 ТБ = 1024 ГБ"; return true; }
            if (fromUnit == "kmh" && toUnit == "mph") { result = value * 0.621371; note = "1 км/ч ≈ 0.6214 mph"; return true; }
            if (fromUnit == "mph" && toUnit == "kmh") { result = value * 1.609344; note = "1 mph = 1.6093 км/ч"; return true; }
            if (fromUnit == "ms" && toUnit == "kmh") { result = value * 3.6; note = "1 м/с = 3.6 км/ч"; return true; }
            if (fromUnit == "kmh" && toUnit == "ms") { result = value / 3.6; note = "1 км/ч = 1/3.6 м/с"; return true; }
            if (fromUnit == "m2" && toUnit == "ft2") { result = value * 10.76391; note = "1 м² ≈ 10.7639 ft²"; return true; }
            if (fromUnit == "ft2" && toUnit == "m2") { result = value / 10.76391; note = "1 ft² ≈ 0.0929 м²"; return true; }
            if (fromUnit == "h" && toUnit == "min") { result = value * 60.0; note = "1 ч = 60 мин"; return true; }
            if (fromUnit == "min" && toUnit == "h") { result = value / 60.0; note = "60 мин = 1 ч"; return true; }
            if (fromUnit == "min" && toUnit == "s") { result = value * 60.0; note = "1 мин = 60 сек"; return true; }
            if (fromUnit == "s" && toUnit == "min") { result = value / 60.0; note = "60 сек = 1 мин"; return true; }
            if (fromUnit == "d" && toUnit == "h") { result = value * 24.0; note = "1 день = 24 ч"; return true; }
            if (fromUnit == "h" && toUnit == "d") { result = value / 24.0; note = "24 ч = 1 день"; return true; }
            return false;
        }

        private static string GetUnitDisplayLabel(string canonical)
        {
            if (canonical == "km") return "км";
            if (canonical == "mi") return "миль";
            if (canonical == "kg") return "кг";
            if (canonical == "lb") return "фунтов";
            if (canonical == "c") return "°C";
            if (canonical == "f") return "°F";
            if (canonical == "cm") return "см";
            if (canonical == "in") return "дюйм";
            if (canonical == "gb") return "ГБ";
            if (canonical == "mb") return "МБ";
            if (canonical == "kb") return "КБ";
            if (canonical == "tb") return "ТБ";
            if (canonical == "kmh") return "км/ч";
            if (canonical == "mph") return "mph";
            if (canonical == "ms") return "м/с";
            if (canonical == "m2") return "м²";
            if (canonical == "ft2") return "ft²";
            if (canonical == "s") return "сек";
            if (canonical == "min") return "мин";
            if (canonical == "h") return "ч";
            if (canonical == "d") return "дн";
            return canonical;
        }

        private static readonly object _ratesLock = new object();
        private static Dictionary<string, double> _rubPerUnit;
        private static bool _ratesRefreshStarted = false;

        private static Dictionary<string, double> GetRubRates()
        {
            lock (_ratesLock)
            {
                if (_rubPerUnit == null)
                {
                    // Built-in baseline rates (RUB per 1 unit) for instant offline response
                    _rubPerUnit = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "RUB", 1.0 },
                        { "USD", 92.0 },
                        { "EUR", 99.5 },
                        { "GBP", 116.5 },
                        { "CNY", 12.7 },
                        { "JPY", 0.61 },
                        { "KZT", 0.19 },
                        { "UAH", 2.25 }
                    };
                    TryLoadCachedRates();
                    TriggerDailyRatesRefresh();
                }
                return _rubPerUnit;
            }
        }

        private static string GetCurrencyCachePath()
        {
            string dir = (ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.BaseDir))
                ? ShellController.Instance.BaseDir
                : AppDomain.CurrentDomain.BaseDirectory;
            return IOPath.Combine(dir, "currency_rates.json");
        }

        private static void TryLoadCachedRates()
        {
            try
            {
                string path = GetCurrencyCachePath();
                if (!File.Exists(path)) return;
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, double> cached = ser.Deserialize<Dictionary<string, double>>(json);
                if (cached != null)
                {
                    foreach (KeyValuePair<string, double> kvp in cached)
                    {
                        if (kvp.Value > 0.0) _rubPerUnit[kvp.Key] = kvp.Value;
                    }
                }
            }
            catch { }
        }

        private static void TriggerDailyRatesRefresh()
        {
            if (_ratesRefreshStarted) return;
            _ratesRefreshStarted = true;
            try
            {
                string path = GetCurrencyCachePath();
                if (File.Exists(path) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalHours < 18.0)
                {
                    return;
                }
            }
            catch { }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    using (WebClient wc = new WebClient())
                    {
                        wc.Encoding = Encoding.UTF8;
                        string json = wc.DownloadString("https://www.cbr-xml-daily.ru/daily_json.js");
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                        if (root == null || !root.ContainsKey("Valute")) return;
                        Dictionary<string, object> valutes = root["Valute"] as Dictionary<string, object>;
                        if (valutes == null) return;

                        Dictionary<string, double> updated = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                        updated["RUB"] = 1.0;
                        string[] codes = new string[] { "USD", "EUR", "GBP", "CNY", "JPY", "KZT", "UAH" };
                        for (int i = 0; i < codes.Length; i++)
                        {
                            object vo;
                            if (!valutes.TryGetValue(codes[i], out vo)) continue;
                            Dictionary<string, object> vd = vo as Dictionary<string, object>;
                            if (vd == null || !vd.ContainsKey("Value") || !vd.ContainsKey("Nominal")) continue;
                            double val = Convert.ToDouble(vd["Value"], CultureInfo.InvariantCulture);
                            double nom = Convert.ToDouble(vd["Nominal"], CultureInfo.InvariantCulture);
                            if (nom > 0.0 && val > 0.0) updated[codes[i]] = val / nom;
                        }
                        lock (_ratesLock)
                        {
                            foreach (KeyValuePair<string, double> kvp in updated) _rubPerUnit[kvp.Key] = kvp.Value;
                        }
                        string path = GetCurrencyCachePath();
                        File.WriteAllText(path, ser.Serialize(updated), Encoding.UTF8);
                    }
                }
                catch { }
            });
        }

        private static string NormalizeCurrency(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string c = raw.Trim().ToLowerInvariant();
            if (c == "usd" || c == "$" || c == "долл" || c == "доллар" || c == "долларов") return "USD";
            if (c == "eur" || c == "€" || c == "евро") return "EUR";
            if (c == "rub" || c == "₽" || c == "р" || c == "руб" || c == "рублей" || c == "рубля") return "RUB";
            if (c == "gbp" || c == "£" || c == "фунт") return "GBP";
            if (c == "cny" || c == "¥" || c == "юань" || c == "юаней") return "CNY";
            if (c == "jpy" || c == "иен" || c == "иена") return "JPY";
            if (c == "kzt" || c == "тенге") return "KZT";
            if (c == "uah" || c == "грн") return "UAH";
            return null;
        }

        public static SpotlightResultItem TryBuildCurrencyResult(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            Match m = Regex.Match(query.Trim(),
                @"^(\d+(?:[.,]\d+)?)\s*([a-zA-Zа-яА-ЯёЁ\$€£₽¥]+)(?:\s+(?:to|in|в)\s+([a-zA-Zа-яА-ЯёЁ\$€£₽¥]+))?$",
                RegexOptions.IgnoreCase);
            if (!m.Success) return null;

            string fromCur = NormalizeCurrency(m.Groups[2].Value);
            if (string.IsNullOrEmpty(fromCur)) return null;
            string toCur = m.Groups[3].Success ? NormalizeCurrency(m.Groups[3].Value) : (fromCur == "RUB" ? "USD" : "RUB");
            if (string.IsNullOrEmpty(toCur) || string.Equals(fromCur, toCur, StringComparison.OrdinalIgnoreCase)) return null;

            double amount;
            if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out amount))
                return null;

            Dictionary<string, double> rates = GetRubRates();
            double fromRate, toRate;
            lock (_ratesLock)
            {
                if (!rates.TryGetValue(fromCur, out fromRate) || !rates.TryGetValue(toCur, out toRate) || toRate <= 0.0)
                    return null;
            }
            double result = (amount * fromRate) / toRate;
            string outFormatted = Math.Round(result, 2).ToString("0.00", CultureInfo.InvariantCulture);
            string fullResult = outFormatted + " " + toCur;

            return new SpotlightResultItem
            {
                Title = FormatNumber(amount) + " " + fromCur + " = " + fullResult,
                Subtitle = string.Format("Курс: 1 {0} ≈ {1} {2} • Enter — скопировать", fromCur, (fromRate / toRate).ToString("0.####", CultureInfo.InvariantCulture), toCur),
                Badge = "Валюта",
                Category = "Конвертер валют",
                SfIconName = "info",
                HeroValue = fullResult,
                HeroCaption = FormatNumber(amount) + " " + fromCur,
                PrimaryActionLabel = "Копировать (Enter)",
                OnExecute = delegate
                {
                    ClipboardUtil.CopyTextSafe(outFormatted);
                    if (ShellController.Instance != null)
                        ShellController.Instance.ShowOsd("info", "Скопировано: " + fullResult, -1.0);
                }
            };
        }

        private static string FormatNumber(double value)
        {
            double rounded = Math.Round(value, 4);
            if (Math.Abs(rounded) >= 1e9 || (Math.Abs(rounded) > 0 && Math.Abs(rounded) < 1e-4))
            {
                return value.ToString("G8", CultureInfo.InvariantCulture);
            }
            return rounded.ToString("0.####", CultureInfo.InvariantCulture);
        }

    }
}
