using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SkiaSharp;
using Windows.UI;


using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Models;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Windows.UI.Shell;
using WinUI3Localizer;


namespace CryptoPortfolioTracker.Converters;

public class Functions
{
    private static readonly Settings? _settings = App.Container.GetService<Settings>();
    private static readonly IExchangeRateService? _exchangeRateService = App.Container.GetService<IExchangeRateService>();

    public static Visibility TrueToVisible(bool value)
    {
        return value ? Visibility.Visible : Visibility.Collapsed;
    }
    public static Visibility TrueToVisible(bool? value)
    {
        return value is not null && value == true ? Visibility.Visible : Visibility.Collapsed;
    }
    public static Visibility TrueToVisible(object value)
    {
        if (value is bool _val)
        {
            return  _val == true ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Visible;
    }

    public static Visibility FalseToVisible(bool value)
    {
        return value ? Visibility.Collapsed : Visibility.Visible;
    }
    public static ScrollBarVisibility TrueToHidden(bool value)
    {
        return value ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Visible;
    }

    public static bool InvertBool(bool value)
    {
        return !value;
    }
    public static bool InvertBool(bool? value)
    {
        if (value is null) return false;

        return !(bool)value;
    }
    public static ScrollMode TrueToScrollModeDisabled(bool value)
    {
        return (bool)value ? Microsoft.UI.Xaml.Controls.ScrollMode.Disabled : Microsoft.UI.Xaml.Controls.ScrollMode.Enabled;
    }
    public static Uri FormatUri(string value)
    {
        string result = string.Empty;
        try
        {
            if (value != string.Empty)
            {
                var uriWithoutQuery = ((string)value).Split('?')[0];
                var fileName = Path.GetFileName(uriWithoutQuery);
                string iconPath;

                if (fileName != "QuestionMarkBlue.png")
                {
                    iconPath = Path.Combine(AppConstants.IconsPath, fileName);
                }
                else
                {
                    iconPath = Path.Combine(AppConstants.AppPath, "Assets", fileName);
                }

                //*** get cached icon
                if (File.Exists(iconPath))
                {
                    result = iconPath;
                }
                else
                {
                    result = (string)value;
                }
            }
            else
            {
                result = AppConstants.AppPath + "\\Assets\\QuestionMarkRed.png";
            }
        }
        catch
        {
            //do nothing
        }
        return new Uri(result);
    }

    public static string FormatValueToString(double value, string format)
    {
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        if (value is double number && format == "$ {0:0.########}")
        {
            long integerPartLength = Math.Abs((long)number).ToString().Length;
            int decimalPlaces = Math.Max(0, 9 - (int)integerPartLength);
            decimalPlaces = decimalPlaces == 1 ? 2 : decimalPlaces;
            format = "$ {0:F" + decimalPlaces.ToString() + "}";
        }
        return string.Format(ci, format, value);
    }
    public static string FormatQuantityToString(double value, string format)
    {
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var isValueAsterix = _settings.AreValuesMasked;
        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        if (value is double number && format == "$ {0:0.########}")
        {
            long integerPartLength = Math.Abs((long)number).ToString().Length;
            int decimalPlaces = Math.Max(0, 9 - (int)integerPartLength);
            decimalPlaces = decimalPlaces == 1 ? 2 : decimalPlaces;
            format = "$ {0:F" + decimalPlaces.ToString() + "}";
        }
        return string.Format(ci, format, value);
    }

    public static string FormatCurrencyToString(double value, string format)
    {
        //*** Currency is always in USD, so we need to convert to EUR if needed
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var isValueAsterix = _settings.AreValuesMasked;
        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var symbol = _settings.Currency == "eur" ? "€" : "$";
        var rate = symbol == "€" ? _exchangeRateService.EurUsdRate : 1.0;

        //if (value is double number && format == "{0:0.########}")
        //{
        //    long integerPartLength = Math.Abs((long)number).ToString().Length;
        //    int decimalPlaces = Math.Max(0, 9 - (int)integerPartLength);
        //    decimalPlaces = decimalPlaces == 1 ? 2 : decimalPlaces;
        //    format = "{0:F" + decimalPlaces.ToString() + "}";
        //}
        return string.Format(ci, symbol + " " + format, value / rate);
    }

    public static string FormatMarketCapToString(double value, string format)
    {
        //*** Currency is always in USD, so we need to convert to EUR if needed
        if (string.IsNullOrEmpty(format))
        {
            return value.ToString();
        }

        var isValueAsterix = _settings.AreValuesMasked;
        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity(value))
        {
            return "-";
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var symbol = _settings.Currency == "eur" ? "€" : "$";
        var rate = symbol == "€" ? _exchangeRateService.EurUsdRate : 1.0;

        var convertedValue = value / rate;

        // compact format for large numbers
        if (Math.Abs(convertedValue) >= 1_000)
        {
            string suffix;
            double scaledValue;

            if (Math.Abs(convertedValue) >= 1_000_000_000_000)
            {
                suffix = "T";
                scaledValue = convertedValue / 1_000_000_000_000;
            }
            else if (Math.Abs(convertedValue) >= 1_000_000_000)
            {
                suffix = "B";
                scaledValue = convertedValue / 1_000_000_000;
            }
            else if (Math.Abs(convertedValue) >= 1_000_000)
            {
                suffix = "M";
                scaledValue = convertedValue / 1_000_000;
            }
            else
            {
                suffix = "K";
                scaledValue = convertedValue / 1_000;
            }

            return $"{symbol} {scaledValue.ToString("0.##", ci)}{suffix}";
        }

        if (value is double number && format == "{0:0.########}")
        {
            long integerPartLength = Math.Abs((long)number).ToString().Length;
            int decimalPlaces = Math.Max(0, 9 - (int)integerPartLength);
            decimalPlaces = decimalPlaces == 1 ? 2 : decimalPlaces;
            format = "{0:F" + decimalPlaces.ToString() + "}";
        }

        return string.Format(ci, symbol + " " + format, convertedValue);
    }

    public static string FormatCapitalFlowToString(double value, string format)
    {
        //*** CapitalFlow is always in AppCurrency, so no need to convert to USD or EUR ***/
        // Only set the correct currency symbol based on the app settings.
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var isValueAsterix = _settings.AreValuesMasked;
        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var symbol = _settings.Currency == "eur" ? "€" : "$";

        if (value is double number && format == "{0:0.########}")
        {
            long integerPartLength = Math.Abs((long)number).ToString().Length;
            int decimalPlaces = Math.Max(0, 9 - (int)integerPartLength);
            decimalPlaces = decimalPlaces == 1 ? 2 : decimalPlaces;
            format = "{0:F" + decimalPlaces.ToString() + "}";
        }
        return string.Format(ci, symbol + " " + format, value);
    }

    public static string FormatPercentToString(double value, string format)
    {
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        if (double.IsInfinity((double)value))
        {
            return "-";
        }
        return string.Format(ci, format, value);
    }

    public static string FormatNetProfitLossPercToString(double value, string format)
    {
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        if (double.IsInfinity((double)value))
        {
            return "∞";
        }
        return string.Format(ci, format, value);
    }

    public static SolidColorBrush DoubleToColour(double value, string parameter = "")
    {
        var netInvestColor = new SolidColorBrush(Colors.Goldenrod);
       // var baseColor = Settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark ?
        var baseColor = _settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark ?
            new SolidColorBrush(Colors.White)
            : new SolidColorBrush(Colors.Black);

        var greenColor = new SolidColorBrush(Colors.ForestGreen);
        
        if (parameter == "NetInvestment")
        {
            return (double)value <= 0 ? netInvestColor : baseColor;
        }

        //if (Settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark)
        if (_settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark)
        {
            greenColor = new SolidColorBrush(Colors.LimeGreen);
        }
        return (double)value < 0 ? new SolidColorBrush(Colors.Red) : greenColor;
    }
    public static Int32 FontSizeToImageSize(double value)
    {
        switch (value)
        {
            case 14:
                {
                    return 25;
                }
            case 16:
                {
                    return 32;
                }
            case 18:
                {
                    return 40;
                }
            default: return 32;
        }
    }
    public static ImageSource StringToImageSource(string value)
    {
        return new BitmapImage(new Uri(string.IsNullOrWhiteSpace(value) ? AppConstants.AppPath + "\\Assets\\QuestionMarkRed.png" : value));
    }
    public static ImageSource TransactionDirectionToBitmapImage(MutationDirection value)
    {
        var imagePath = (MutationDirection)value == MutationDirection.In ?
            AppConstants.AppPath + "\\Assets\\Wallet_Plus.png" :
            AppConstants.AppPath + "\\Assets\\Wallet_Minus.png";
        return new BitmapImage(new Uri(imagePath));
    }
    public static string TransactionKindToString(TransactionKind value)
    {
        return ((TransactionKind)value).AsDisplayString();

    }
    public static string DateTimeToString(DateTime value)
    {
        return value.ToString("dd-MM-yyyy");
    }
    public static string AddPrefixAndSuffixToString(string value, string prefix, string suffix)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }
        return prefix + value.ToString() + suffix;
    }
    public static string AddPrefixAndSuffixToString(double value, string prefix, string suffix)
    {
        return prefix + value.ToString() + suffix;
    }
    public static string FormatDoubleAndAddSuffix(double value, string format, string suffix)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return value.ToString() + suffix;
        }
        return value.ToString(format, CultureInfo.InvariantCulture) + suffix;
    }
    public static Visibility ZeroToCollapsed(double value)
    {
        return value == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
    public static Visibility TransactionKindToVisibility(TransactionKind value)
    {
        return value == TransactionKind.Deposit ||
                value == TransactionKind.Withdraw ||
                value == TransactionKind.Transfer ? Visibility.Collapsed : Visibility.Visible;
    }
    public static string SetNotAssignedToEmpty(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value == "- Not Assigned -")
        {
            return string.Empty;
        }

        return value;
    }
    public static string Int32ToString(Int32 value, string format)
    {
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var isValueAsterix = _settings.AreValuesMasked;

        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }
        return string.Format(ci, format, value);
    }

    public static SolidColorBrush PriceLevelTypeToForegroundColor(ICollection<PriceLevelDisplay> value)
    {
        bool isDarkTheme = _settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark;

        SolidColorBrush aboveLevelColor = isDarkTheme ? new SolidColorBrush(Colors.LimeGreen) : new SolidColorBrush(Colors.DarkGreen);
        SolidColorBrush belowLevelColor = isDarkTheme ? new SolidColorBrush(Colors.Red) : new SolidColorBrush(Colors.DarkRed);
        SolidColorBrush baseColor = isDarkTheme ? new SolidColorBrush(Colors.White) : new SolidColorBrush(Colors.Black);

        if (value is List<PriceLevelDisplay> levels)
        {
            foreach (var level in levels)
            {
                if (level.Status == PriceLevelStatus.TaggedPrice)
                {
                    return level.Type switch
                    {
                        PriceLevelType.TakeProfit => aboveLevelColor,
                        PriceLevelType.Buy => belowLevelColor,
                        PriceLevelType.Stop => belowLevelColor,
                        _ => baseColor
                    };
                }
            }
        }

        return baseColor;
    }

    public static SolidColorBrush PriceLevelTypeToBackgroundColor(ICollection<PriceLevelDisplay> value)
    {
        bool isDarkTheme = _settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark;

        SolidColorBrush baseColor = new(Colors.Transparent);
        SolidColorBrush belowBuyColor = isDarkTheme ? new SolidColorBrush(Colors.LimeGreen) { Opacity = 0.1} : new SolidColorBrush(Colors.DarkGreen) { Opacity = 0.1};
        SolidColorBrush belowStopColor = new(Colors.DarkOrange) { Opacity = 0.1 };

        if (value is List<PriceLevelDisplay> levels)
        {
            foreach (var level in levels)
            {
                if (level.Status == PriceLevelStatus.TaggedPrice)
                {
                    return level.Type switch
                    {
                        PriceLevelType.Buy => belowBuyColor,
                        PriceLevelType.Stop => belowStopColor,
                        _ => baseColor
                    };
                }
            }
        }

        return baseColor;
    }


    public static string GetAndFormatAssetAverageCost(ICollection<AssetDisplay> value, string parameter)
    {
        double avgCost = 0;

        if (value is List<AssetDisplay> assets && assets.Any())
        {
            double totalQty = 0;
            double totalCost = 0;
            foreach (var asset in assets)
            {
                totalQty += asset.Qty;
                totalCost += asset.Qty * asset.AverageCostPrice;
            }

            if (totalQty != 0)
            {
                avgCost = totalCost / totalQty;
            }
        }
        else
        {
            return string.Empty;
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        if (!string.IsNullOrWhiteSpace(parameter))
        {
            return string.Format(ci, parameter, avgCost);
        }
        else
        {
            return avgCost.ToString();
        }

    }

    public static ICollection<CoinDisplay> FilterAssetCoins(ICollection<CoinDisplay> value)
    {
        //*** TotalValue is taken into account to avoid rare layoutCycle error in case of Coin is an Asset (has mutations) but TotalValue of Narrative is 0.
        ICollection<CoinDisplay> assetCoins = [];

        if (value is null || !value.Any()) return assetCoins; 
        
        foreach (var coin in value)
        {
            if (coin.IsAsset)
            {
                assetCoins.Add(coin);
            }
        }
        return assetCoins;
    }

    public static SolidColorBrush PriceLevelToColor(ICollection<PriceLevelDisplay> value1, int index)
    {
        bool isDarkTheme = _settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark;
        var baseColor = isDarkTheme ? new SolidColorBrush(Colors.White) : new SolidColorBrush(Colors.Black);
        var grayedOutColor = new SolidColorBrush(Colors.Gray);
        
        if (!(value1 is List<PriceLevelDisplay> priceLevels && index <= priceLevels.Count - 1)) { return grayedOutColor; }
        
        SolidColorBrush withinRangeColor = isDarkTheme ? new SolidColorBrush(Colors.Green) : new SolidColorBrush(Colors.DarkGreen);
        SolidColorBrush closeToColor = isDarkTheme ? new SolidColorBrush(Colors.LimeGreen) : new SolidColorBrush(Colors.Green);

        var levelValue = priceLevels[index].Value;
        var dist = priceLevels[index].DistanceToValuePerc;

        if (levelValue <= 0)
        {
            return grayedOutColor;
        }

        var WithinRangePerc = _settings.WithinRangePerc;
        var CloseToLevelPerc = _settings.CloseToPerc;

        if (index < 3 && dist is double val)
        {
            if (double.IsInfinity(val))
            {
                return grayedOutColor;
            }
            if (Math.Abs(val) <= CloseToLevelPerc)
            {
                return closeToColor;
            }
            if (Math.Abs(val) <= WithinRangePerc)
            {
                return withinRangeColor;
            }
        }
        else if (index == 3 && dist is double val2)
        {
            if (double.IsInfinity(val2))
            {
                return grayedOutColor;
            }
            if (Math.Abs(val2) <= CloseToLevelPerc)
            {
                return closeToColor;
            }
            if (Math.Abs(val2) <= WithinRangePerc)
            {
                return withinRangeColor;
            }
        }

        return baseColor;
    }
    public static string? PriceLevelToNote(ICollection<PriceLevelDisplay> priceLevels, PriceLevelType type)
    {
        var priceLevel = priceLevels.FirstOrDefault(x => x.Type == type);

        return priceLevel != null ? priceLevel.Note : string.Empty;
    }

    public static string FormatDistanceToLevelToString(ICollection<PriceLevelDisplay> value1, int index, string format)
    {
        if (index > value1.Count - 1) return "-";
        var value = (value1.ElementAt(index) as PriceLevelDisplay).DistanceToValuePerc;
        
        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var isValueAsterix = _settings.AreValuesMasked;

        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }
        return string.Format(ci, format, value);
    }
    public static string FormatPriceLevelToString(ICollection<PriceLevelDisplay> value1, int index, string format)
    {
        if (index > value1.Count - 1) return "-";

        var value = (value1.ElementAt(index) as PriceLevelDisplay).Value;


        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var isValueAsterix = _settings.AreValuesMasked;

        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }

        //if (value is double number && format == "$ {0:0.########}" && number > 0)
        //{
        //    long integerPartLength = Math.Abs((long)number).ToString().Length;
        //    int decimalPlaces = Math.Max(0, 9 - (int)integerPartLength);
        //    decimalPlaces = decimalPlaces == 1 ? 2 : decimalPlaces;
        //    format = "$ {0:F" + decimalPlaces.ToString() + "}";
        //    // '$ {0:F5}'
        //}
        return string.Format(ci, format, value);
    }

    public static string FormatEmaLevelToString(ICollection<PriceLevelDisplay> value1, int index)
    {
        if (index > value1.Count - 1) return "-";

        var value = (value1.ElementAt(index) as PriceLevelDisplay).Value;

        string format = Math.Abs(value) switch
        {
            >= 100000d =>     "0",
            >= 10000d =>      "0.#",
            >= 10d =>         "0.##",
            >= 1d =>          "0.###",
            >= 0.1d =>        "0.####",
            >= 0.01d =>       "0.#####",
            >= 0.001d =>      "0.######",
            >= 0.0001d =>     "0.#######",
            _ => "0.########"
        };


        if (format == null || format == string.Empty)
        {
            return value.ToString();
        }

        var ci = new CultureInfo(_settings.AppCultureLanguage)
        {
            NumberFormat = _settings.NumberFormat
        };

        var isValueAsterix = _settings.AreValuesMasked;

        if (isValueAsterix)
        {
            return "********";
        }

        if (double.IsInfinity((double)value))
        {
            return "-";
        }

        return value.ToString(format, ci);
    }

    public static SolidColorBrush ValueToRedOrGreenBackground(double value)
    {
        var greenColor = new SolidColorBrush(Color.FromArgb(100, SKColors.LimeGreen.Red, SKColors.LimeGreen.Green, SKColors.LimeGreen.Blue));
        var redColor = new SolidColorBrush(Color.FromArgb(100, SKColors.OrangeRed.Red, SKColors.OrangeRed.Green, SKColors.OrangeRed.Blue));
        if (_settings.AppTheme == Microsoft.UI.Xaml.ElementTheme.Dark)
        {
            greenColor = new SolidColorBrush(Color.FromArgb(100, SKColors.DarkGreen.Red, SKColors.DarkGreen.Green, SKColors.DarkGreen.Blue));
            redColor = new SolidColorBrush(Color.FromArgb(100, SKColors.DarkRed.Red, SKColors.DarkRed.Green, SKColors.DarkRed.Blue));
        }

        return (double)value < 0 ? redColor : greenColor;
    }

    public static double TrueToOpacityOne(bool value)
    {
        return (bool)value ? 1.0 : 0.2;
    }
    public static double TrueToOpacity(bool value, double opacity)
    {
        return (bool)value ? opacity : 1.0;
    }

    public static SolidColorBrush MissingForeground(bool value)
    {
        var isMissing = value is bool b && b;

        if (Application.Current is not null)
        {
            var isDark = _settings.AppTheme == ElementTheme.Dark;

            if (isMissing)
            {
                return isDark
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 180, 180, 180))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 110, 110, 110));
            }

            return isDark
                ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 230, 230, 230))
                : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 20, 20, 20));
        }

        return isMissing
            ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 140, 140, 140))
            : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
    }


    public static string FormatMaxQty(double value, string qtyType)
    {
        var loc = Localizer.Get();
        var _double = (double)value;

        var header = qtyType == "QtyA" ? loc.GetLocalizedString("TransactionDialog_QtyHeader") : loc.GetLocalizedString("TransactionDialog_FeeQtyHeader");

        CultureInfo ci;
        if (_settings.NumberFormat.NumberDecimalSeparator == ",")
        {
            ci = new CultureInfo("nl-NL")
            {
                NumberFormat = _settings.NumberFormat
            };
        }
        else
        {
            ci = new CultureInfo("en-US")
            {
                NumberFormat = _settings.NumberFormat
            };
        }

        var maxQty = _double.ToString("0.########", ci);
        var length = maxQty.Length;
        if (length > 9)
        {
            length = 10;
        }

        var finalString = string.Concat(" (max ", maxQty.AsSpan(0, length), ")");
        return _double >= 0 ? header + finalString : header;
    }

    public static GridLength BoolToRowDef(bool value, string trueRowDef, string falseRowDef, XamlRoot root)
    {
        if (string.IsNullOrWhiteSpace(trueRowDef) || string.IsNullOrWhiteSpace(falseRowDef))
        {
            return GridLength.Auto;
        }

        double scale = root?.RasterizationScale ?? 1.0;

        double width = 0;

        if (value && trueRowDef.Contains('*'))
        {
            var rowDef = Convert.ToDouble(trueRowDef.Replace("*", ""));
            return new GridLength(rowDef, GridUnitType.Star);
        }
        else if (value)
        {
            //** adjust return value for selected app font
            switch (_settings.FontSize.ToString())
            {
                case "Small":
                    {
                        width = scale * (Convert.ToInt16(trueRowDef) - 4);
                        break;
                    }
                case "Normal":
                    {
                        width = scale * Convert.ToInt16(trueRowDef);
                        break;
                    }
                case "Large":
                    {
                        width = scale * (Convert.ToInt16(trueRowDef) + 8);
                        break;
                    }
            }
            return new GridLength(width);
        }

        if (falseRowDef.Contains('*'))
        {
            return new GridLength(Convert.ToDouble(falseRowDef.Replace("*", "")), GridUnitType.Star);
        }
        else
        {
            return new GridLength(Convert.ToDouble(falseRowDef));
        }
    }
    public static GridLength FullScreenToGridDef(FullScreenMode value, string parameter, string elements)
    {
        if (string.IsNullOrWhiteSpace(parameter))
        {
            return GridLength.Auto;
        }
        
        GridLength gridDef = parameter.EndsWith('*')
       ? new GridLength(Convert.ToDouble(parameter[..^1]), GridUnitType.Star)
       : new GridLength(Convert.ToDouble(parameter));

        switch (value)
        {
            case FullScreenMode.None:
                {
                    return gridDef;
                }
            case FullScreenMode.HeatMap:
                {
                    if (elements == "HeatMap+PiePortfolio" || elements == "HeatMap+Graph")
                    {
                        return new GridLength(1, GridUnitType.Star);
                    }
                    else
                    {
                        return new GridLength(0);
                    }
                }
            case FullScreenMode.Graph:
                {
                    if (elements == "Graph+PieAccounts" || elements == "HeatMap+Graph")
                    {
                        return new GridLength(1, GridUnitType.Star);
                    }
                    else
                    {
                        return new GridLength(0);
                    }
                }
            case FullScreenMode.PiePortfolio:
                {
                    if (elements == "HeatMap+PiePortfolio" || elements == "PiePortfolio+PieAccounts")
                    {
                        return new GridLength(1, GridUnitType.Star);
                    }
                    else
                    {
                        return new GridLength(0);
                    }
                }
            case FullScreenMode.PieAccounts:
                {
                    if (elements == "Graph+PieAccounts" || elements == "PiePortfolio+PieAccounts")
                    {
                        return new GridLength(1, GridUnitType.Star);
                    }
                    else
                    {
                        return new GridLength(0);
                    }
                }
            case FullScreenMode.PieNarratives:
                {
                    if (elements == "PieNarratives")
                    {
                        return new GridLength(1, GridUnitType.Star);
                    }
                    else
                    {
                        return new GridLength(0);
                    }
                }
            default:
                {
                    return gridDef;
                }
        }
    }
}





