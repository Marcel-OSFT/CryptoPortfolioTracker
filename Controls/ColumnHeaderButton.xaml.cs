using Microsoft.UI.Xaml.Media;
using System.Windows.Input;

namespace CryptoPortfolioTracker.Controls;

public enum SortingOrder
{
    None = 0,
    Descending = 1,
    Ascending = 2,
}

public sealed partial class ColumnHeaderButton : UserControl
{
    public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.Register("CommandParameter", typeof(object), typeof(ColumnHeaderButton), null);

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register("Command", typeof(ICommand), typeof(ColumnHeaderButton), null);

    public static readonly DependencyProperty GroupProperty = DependencyProperty.Register("Group", typeof(string), typeof(ColumnHeaderButton), null);

    public static readonly DependencyProperty HorizontalTextAlignmentProperty = DependencyProperty.Register("HorizontalTextAlignment", typeof(TextAlignment), typeof(ColumnHeaderButton), null);

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.Register("IsEnabled", typeof(bool), typeof(ColumnHeaderButton), null);

    public static readonly DependencyProperty PointerHoverColorProperty = DependencyProperty.Register("PointerHoverColor", typeof(SolidColorBrush), typeof(ColumnHeaderButton), null);

    public static readonly DependencyProperty SortingOrderProperty = DependencyProperty.Register("SortingOrder", typeof(SortingOrder), typeof(ColumnHeaderButton), new PropertyMetadata(0, new PropertyChangedCallback(SortingOrderChangedCallBack)));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register( nameof(Text), typeof(string), typeof(ColumnHeaderButton), new PropertyMetadata(string.Empty, TextChangedCallback));

    private static List<ColumnHeaderButton> _buttons = new();

    private static Brush? _originalBrush;

    public ICommand Command
    {
        get => (ICommand)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public string Group
    {
        get
        {
            var groupValue = GetValue(GroupProperty);
            if (groupValue == null || groupValue.GetType().Name == "Int32")
            {
                return string.Empty;
            }
            return (string)GetValue(GroupProperty);
        }
        set => SetValue(GroupProperty, value);
    }

    public TextAlignment HorizontalTextAlignment
    {
        get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty);
        set => SetValue(HorizontalTextAlignmentProperty, value);
    }

    public bool IsEnabled
    {
        get => (bool)GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    public SolidColorBrush PointerHoverColor
    {
        get => (SolidColorBrush)GetValue(PointerHoverColorProperty);
        set => SetValue(PointerHoverColorProperty, value);
    }

    public SortingOrder SortingOrder
    {
        get => (SortingOrder)GetValue(SortingOrderProperty);
        set => SetValue(SortingOrderProperty, value);
    }

    public string Text
    {
        get => GetValue(TextProperty) as string ?? string.Empty;
        set => SetValue(TextProperty, value);
    }

    public ColumnHeaderButton()
    {
        InitializeComponent();
        SortingOrder = SortingOrder.None;
        _buttons.Add(this);
    }

    private static void ResetAllButtonsInGroup(string group)
    {
        foreach (ColumnHeaderButton btn in _buttons)
        {
            if (btn.IsEnabled && btn.SortingOrder is not SortingOrder.None && btn.Group == group)
            {
                btn.SortingOrder = SortingOrder.None;
                btn.innerText.Foreground = _originalBrush;
            }
        }
    }

    private static void SortingOrderChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColumnHeaderButton button)
        {
            button.UpdateDisplayedText();

            if (button.SortingOrder != SortingOrder.None)
            {
                button.innerText.Foreground = button.PointerHoverColor;
            }
        }
    }

    private static void TextChangedCallback(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColumnHeaderButton button)
        {
            button.UpdateDisplayedText();
        }
    }

    private void Btn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button || !IsEnabled)
        {
            return;
        }

        if (SortingOrder == SortingOrder.None)
        {
            _originalBrush ??= innerText.Foreground;
            ResetAllButtonsInGroup(Group);
            SortingOrder = SortingOrder.Ascending;
            return;
        }

        SortingOrder = SortingOrder == SortingOrder.Ascending
            ? SortingOrder.Descending
            : SortingOrder.Ascending;
    }

    private void UpdateDisplayedText()
    {
        var indicator = SortingOrder switch
        {
            SortingOrder.Ascending => " ↑",
            SortingOrder.Descending => " ↓",
            _ => string.Empty
        };

        innerText.Text = Text + indicator;
    }
}