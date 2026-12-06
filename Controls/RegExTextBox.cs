using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using CommunityToolkit.WinUI;
using CryptoPortfolioTracker.Services;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using System.Text.RegularExpressions;

namespace CryptoPortfolioTracker.Controls;

public enum RegexValidationType
{
    RegExDecimal,
    RegExPositiveDecimal,
    RegExInt,
    RegExPositiveInt,
    RegExEmail,
    RegExPhone
}

public partial class RegExTextBox : TextBox, INotifyPropertyChanged
{
    #region Public Fields

    public static readonly DependencyProperty DecimalSeparatorProperty = DependencyProperty.Register("DecimalSeparator", typeof(string), typeof(RegExTextBox), new PropertyMetadata(0, new PropertyChangedCallback(DecimalSeparatorChangedCallBack)));
    public static readonly DependencyProperty IsEntryValidProperty = DependencyProperty.Register("IsEntryValid", typeof(bool), typeof(RegExTextBox), new PropertyMetadata(0, new PropertyChangedCallback(IsEntryValidChangedCallBack)));
    public static readonly DependencyProperty IsZeroAllowedProperty = DependencyProperty.Register("IsZeroAllowed", typeof(bool), typeof(RegExTextBox), null);
    public static readonly DependencyProperty RegExProperty = DependencyProperty.Register("RegEx", typeof(RegexValidationType), typeof(RegExTextBox), new PropertyMetadata(0, new PropertyChangedCallback(RegExChangedCallBack)));

    #endregion Public Fields

    #region Private Fields

    private const string RegExDecimalEn = "^(-?)([0-9])*(\\.[0-9]+)?$";
    private const string RegExDecimalNl = "^(-?)([0-9])*(\\,[0-9]+)?$";
    private const string RegExEmail = "^([a-z])+@([a-z])+\\.([a-z]+)$";
    private const string RegExIntEn = "^(-?)([0-9])?([^\\.])([0-9])*$";
    private const string RegExIntNl = "^(-?)([0-9])?([^\\,])([0-9])*$";
    private const string RegExPositiveDecimalEn = "^([0-9])*(\\.[0-9]+)?$";
    private const string RegExPositiveDecimalNl = "^([0-9])*(\\,[0-9]+)?$";
    private const string RegExPositiveIntEn = "^([0-9])?([^\\.])([0-9])*$";
    private const string RegExPositiveIntNl = "^([0-9])?([^\\,])([0-9])*$";
    private static bool decimalKeyNumPadEntered;

    private static bool invalidKeyEntered;

    private static RegexValidationType SelectedRegEx;

    private string customRegEx;

    private string? regExChoosen;

    #endregion Private Fields

    #region Public Events

    public event EventHandler<PointerRoutedEventArgs>? PointerPressed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? TextChanged;

    #endregion Public Events

    #region Public Properties

    public bool AnimateBorder { get; set; } = true;

    public string CustomRegEx
    {
        get => customRegEx;
        set
        {
            if (value == customRegEx)
            {
                return;
            }
            customRegEx = value;
            TextBoxExtensions.SetRegex(this, customRegEx);
            OnPropertyChanged();
        }
    }

    public string DecimalSeparator
    {
        get
        {
            if (GetValue(DecimalSeparatorProperty).GetType().Name == "Int32")
            {
                return string.Empty;
            }
            return (string)GetValue(DecimalSeparatorProperty);
        }
        set => SetValue(DecimalSeparatorProperty, value);
    }

    public bool IsEntryValid
    {
        get => (bool)GetValue(IsEntryValidProperty);
        set => SetValue(IsEntryValidProperty, value);
    }

    public bool IsZeroAllowed
    {
        get => (bool)GetValue(IsZeroAllowedProperty);
        set => SetValue(IsZeroAllowedProperty, value);
    }

    public RegexValidationType RegEx
    {
        get => (RegexValidationType)GetValue(RegExProperty);
        set => SetValue(RegExProperty, value);
    }

    #endregion Public Properties

    #region Public Constructors

    public RegExTextBox()
    {
        DefaultStyleKey = typeof(TextBox);
        AddHandler(TextBox.PointerPressedEvent, new PointerEventHandler(This_PointerPressed), true);
        LostFocus += RegExTextBox_LostFocus;
        customRegEx = string.Empty;
    }

    #endregion Public Constructors

    #region Protected Methods

    protected override void OnApplyTemplate()
    {
        if (CustomRegEx != null && CustomRegEx != string.Empty)
        {
            regExChoosen = CustomRegEx;
        }
        TextBoxExtensions.SetValidationMode(this, TextBoxExtensions.ValidationMode.Forced);
        (this as TextBox).TextChanged += TextEntryChanged;
        if (AnimateBorder)
        {
            InitBorderBrush();
        }
        base.OnApplyTemplate();
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    #endregion Protected Methods

    #region Private Methods

    private static bool CanEnterDecimal(RegExTextBox textBox, VirtualKey key, int keyCode, bool isDecimal, string decimalChar, int decimalKey)
    {
        return isDecimal
            && !textBox.Text.Contains(decimalChar)
            && (keyCode == decimalKey || key == VirtualKey.Decimal);
    }

    private static bool CanEnterNegative(RegExTextBox textBox, VirtualKey key, int keyCode, bool isOnlyPositive)
    {
        return textBox.SelectionStart == 0
            && !isOnlyPositive
            && (!textBox.Text.Contains('-') || textBox.SelectedText.Length == textBox.Text.Length)
            && (key == VirtualKey.Subtract || keyCode == 189);
    }

    private static void DecimalSeparatorChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RegExTextBox tbox)
        {
            tbox.SetRegex(tbox.RegEx);
        }
    }

    private static void HandleOtherNumericKey(RegExTextBox textBox, KeyRoutedEventArgs e, bool isDecimal, bool isOnlyPositive, string decimalChar, int decimalKey)
    {
        var keyCode = Convert.ToInt32(e.Key);

        if (CanEnterDecimal(textBox, e.Key, keyCode, isDecimal, decimalChar, decimalKey))
        {
            if (e.Key == VirtualKey.Decimal)
            {
                decimalKeyNumPadEntered = true;
            }

            return;
        }

        if (!CanEnterNegative(textBox, e.Key, keyCode, isOnlyPositive)
            && e.Key != VirtualKey.Tab)
        {
            invalidKeyEntered = true;
        }
    }

    private static bool IsDigitKey(VirtualKey key)
    {
        return (key >= VirtualKey.Number0 && key <= VirtualKey.Number9)
            || (key >= VirtualKey.NumberPad0 && key <= VirtualKey.NumberPad9);
    }

    private static void IsEntryValidChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if ((d is RegExTextBox tbox) && tbox.AnimateBorder)
        {
            tbox.SetBorderColor();
        }
    }

    private static void KeyDownNumeric(object sender, KeyRoutedEventArgs e, bool _isDecimal, bool _isOnlyPositive)
    {
        if (sender is not RegExTextBox textBox)
        {
            return;
        }

        invalidKeyEntered = false;
        decimalKeyNumPadEntered = false;

        var decimalChar = textBox.DecimalSeparator;
        var decimalKey = decimalChar == "." ? 190 : 188;

        if (!IsDigitKey(e.Key) && e.Key != VirtualKey.Back)
        {
            HandleOtherNumericKey(textBox, e, _isDecimal, _isOnlyPositive, decimalChar, decimalKey);
        }

        var shiftState = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift);
        if (shiftState.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
        {
            invalidKeyEntered = true;
        }
    }

    private static void RegExChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {   // process logic
        if (d is RegExTextBox thisInstance)
        {
            thisInstance.SetRegex((RegexValidationType)e.NewValue);
        }
    }

    private bool HandleDecimalKeyEntry(object sender)
    {
        if (!decimalKeyNumPadEntered)
        {
            return false;
        }

        var cursorPosition = SelectionStart - 1;
        if (cursorPosition < 0)
        {
            return true;
        }

        Text = Text.Remove(cursorPosition, 1);
        if (sender is not RegExTextBox thisInstance)
        {
            return true;
        }

        Text += thisInstance.DecimalSeparator;
        SelectionStart = cursorPosition + 1;
        decimalKeyNumPadEntered = false;
        return true;
    }

    private bool HandleInvalidKeyEntry()
    {
        if (!invalidKeyEntered)
        {
            return false;
        }

        var cursorPosition = SelectionStart - 1;
        if (cursorPosition >= 0)
        {
            Text = Text.Remove(cursorPosition, 1);
            SelectionStart = cursorPosition;
            invalidKeyEntered = false;
        }

        return true;
    }

    private void InitBorderBrush()
    {
        if (Text == "0" && IsZeroAllowed && SelectedRegEx != RegexValidationType.RegExEmail && SelectedRegEx != RegexValidationType.RegExPhone)
        {
            BorderBrush = new SolidColorBrush(Colors.Green) { Opacity = 0.5 };
        }
    }

    private void SetBorderColor()
    {
        var color = IsEntryValid ? Colors.Green : Colors.Red;
        BorderBrush = IsEnabled ? new SolidColorBrush(color) { Opacity = 0.5 } : new SolidColorBrush(color) { Opacity = 0 }; // Set opacity to 50% or 0%
    }

    private void SetRegex(RegexValidationType value)
    {
        if (DecimalSeparator == string.Empty) { return; }
        SelectedRegEx = value;
        switch (SelectedRegEx)
        {
            case RegexValidationType.RegExPositiveDecimal:
                regExChoosen = DecimalSeparator == "." ? RegExPositiveDecimalEn : RegExPositiveDecimalNl;
                KeyDown += (sender, e) => KeyDownNumeric(sender, e, true, true);
                break;

            case RegexValidationType.RegExPositiveInt:
                regExChoosen = DecimalSeparator == "." ? RegExPositiveIntEn : RegExPositiveIntNl;
                KeyDown += (sender, e) => KeyDownNumeric(sender, e, false, true);
                break;

            case RegexValidationType.RegExEmail:
                regExChoosen = RegExEmail;
                break;

            case RegexValidationType.RegExPhone:
                break;

            case RegexValidationType.RegExDecimal:
                regExChoosen = DecimalSeparator == "." ? RegExDecimalEn : RegExDecimalNl;
                KeyDown += (sender, e) => KeyDownNumeric(sender, e, true, false);
                break;

            case RegexValidationType.RegExInt:
                regExChoosen = DecimalSeparator == "." ? RegExIntEn : RegExIntNl;
                KeyDown += (sender, e) => KeyDownNumeric(sender, e, false, false);
                break;
        }
        TextBoxExtensions.SetRegex(this, regExChoosen);
    }

    private void TextEntryChanged(object sender, RoutedEventArgs e)
    {
        if (HandleInvalidKeyEntry() || HandleDecimalKeyEntry(sender))
        {
            return;
        }

        ValidateTextEntry();
        OnPropertyChanged(nameof(Text));
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    private void This_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        PointerPressed?.Invoke(this, e);
    }

    private void ValidateTextEntry()
    {
        var requiresInput = Text == string.Empty
            || (Text == "0" && !IsZeroAllowed);

        if (requiresInput
            && SelectedRegEx != RegexValidationType.RegExEmail
            && SelectedRegEx != RegexValidationType.RegExPhone)
        {
            IsEntryValid = false;
            return;
        }

        IsEntryValid = regExChoosen is not null
            && Text == Regex.Match(Text, regExChoosen).Value;
    }

    private void RegExTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(Text))
        {
            Text = "0";
        }
    }

    #endregion Private Methods
}