using Microsoft.UI;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace CryptoPortfolioTracker.Controls;

public sealed class SuggestionChosenOnEnterEventArgs : EventArgs
{
    public string Text { get; }

    public SuggestionChosenOnEnterEventArgs(string text) => Text = text;
}

public sealed partial class AutoSuggestBoxWithValidation : UserControl
{
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register("Header", typeof(string), typeof(AutoSuggestBoxWithValidation), null);
    public static readonly DependencyProperty IsEntryMatchedProperty = DependencyProperty.Register("IsEntryMatched", typeof(bool), typeof(AutoSuggestBoxWithValidation), new PropertyMetadata(0, new PropertyChangedCallback(IsEntryMatchedChangedCallBack)));
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register("ItemsSource", typeof(List<string>), typeof(AutoSuggestBoxWithValidation), new PropertyMetadata(0, new PropertyChangedCallback(ItemsSourceChangedCallBack)));
    public static readonly DependencyProperty MyPlaceholderTextProperty = DependencyProperty.Register("MyPlaceholderText", typeof(string), typeof(AutoSuggestBoxWithValidation), new PropertyMetadata(0, new PropertyChangedCallback(PlaceholderTextChangedCallBack)));
    public static readonly DependencyProperty MyTextProperty = DependencyProperty.Register("MyText", typeof(string), typeof(AutoSuggestBoxWithValidation), new PropertyMetadata(0, new PropertyChangedCallback(TextEntryChangedCallBack)));

    private static readonly ILocalizer loc = Localizer.Get();
    private List<string> suitableItems = [];

    public event EventHandler<KeyRoutedEventArgs>? KeyDown;

    public event EventHandler<AutoSuggestBoxSuggestionChosenEventArgs>? SuggestionChosen;

    public event EventHandler<SuggestionChosenOnEnterEventArgs>? SuggestionChosenOnEnter;

    public event EventHandler? TextChanged;

    public bool AnimateBorder { get; set; } = true;

    public string Header
    {
        get
        {
            if (GetValue(HeaderProperty).GetType().Name == "Int32")
            {
                return string.Empty;
            }
            return (string)GetValue(HeaderProperty);
        }
        set => SetValue(HeaderProperty, value);
    }

    public bool IsEntryMatched
    {
        get
        {
            if (GetValue(IsEntryMatchedProperty).GetType().Name == "Int32")
            {
                return false;
            }
            return (bool)GetValue(IsEntryMatchedProperty);
        }
        set => SetValue(IsEntryMatchedProperty, value);
    }

    public bool IsPlaceholderSet { get; set; } = false;

    public List<string> ItemsSource
    {
        get
        {
            if (GetValue(ItemsSourceProperty).GetType().Name == "Int32")
            {
                return [];
            }
            return (List<string>)GetValue(ItemsSourceProperty);
        }
        set => SetValue(ItemsSourceProperty, value);
    }

    public string MyPlaceholderText
    {
        get
        {
            if (GetValue(MyPlaceholderTextProperty).GetType().Name == "Int32")
            {
                return string.Empty;
            }
            return (string)GetValue(MyPlaceholderTextProperty);
        }
        set => SetValue(MyPlaceholderTextProperty, value);
    }

    public string MyText
    {
        get
        {
            if (GetValue(MyTextProperty).GetType().Name == "Int32")
            {
                return string.Empty;
            }
            return (string)GetValue(MyTextProperty);
        }
        set => SetValue(MyTextProperty, value);
    }

    public AutoSuggestBoxWithValidation()
    {
        InitializeComponent();
        //** PointerPressedEvent needs to be added is this 'special' way.
        //This because its handled earlier in the system and not passed through.
        innerASBox.AddHandler(TextBox.PointerPressedEvent, new PointerEventHandler(InnerASBox_PointerPressed), true);
        innerASBox.AddHandler(TextBox.KeyDownEvent, new KeyEventHandler(InnerASBox_KeyDown), true);
        innerASBox.Visibility = Visibility.Collapsed;
    }

    public void CloseSuggestions()
    {
        innerASBox.IsSuggestionListOpen = false;
    }

    public void FocusSearchBox()
    {
        // focus the real input control, not the wrapper UserControl
        innerASBox.Focus(FocusState.Programmatic);
        innerASBox.IsSuggestionListOpen = false;
    }

    private static void IsEntryMatchedChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AutoSuggestBoxWithValidation thisBox && thisBox.AnimateBorder)
        {
            thisBox.SetBorderColor();
        }
    }

    private static void ItemsSourceChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d.GetValue(ItemsSourceProperty).GetType().FullName == "System.Int32")
        {
            return;
        }

        var list = (List<string>)d.GetValue(ItemsSourceProperty);
        var thisBox = (AutoSuggestBoxWithValidation)d;
        if (thisBox.innerASBox.ItemsSource == null || !thisBox.innerASBox.ItemsSource.Equals(list))
        {
            thisBox.innerASBox.ItemsSource = list;
        }

        if (list.Count > 0 && thisBox.MyText != string.Empty)
        {
            thisBox.IsEntryMatched = thisBox.DoesEntryMatch();
        }

        if (!thisBox.IsPlaceholderSet)
        {
            thisBox.innerASBox.PlaceholderText = thisBox.innerASBox.Items.Count > 0
                ? loc.GetLocalizedString("ASBox_SelectItem_Msg")
                : loc.GetLocalizedString("ASBox_NoItems_Msg");
        }
        else
        {
            thisBox.innerASBox.PlaceholderText = thisBox.MyPlaceholderText;
        }
        thisBox.innerASBox.IsSuggestionListOpen = false;
    }

    private static void PlaceholderTextChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var thisBox = (AutoSuggestBoxWithValidation)d;

        if (thisBox.MyPlaceholderText != null
            && thisBox.MyPlaceholderText != loc.GetLocalizedString("ASBox_SelectItem_Msg")
            && thisBox.MyPlaceholderText != loc.GetLocalizedString("ASBox_NoItems_Msg"))
        {
            thisBox.IsPlaceholderSet = true;
        }
    }

    private static void TextEntryChangedCallBack(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var thisBox = (AutoSuggestBoxWithValidation)d;

        if (thisBox.innerASBox.Visibility == Visibility.Collapsed && (string)e.NewValue == "")
        {
            thisBox.innerASBox.Visibility = Visibility.Visible;
        }
        thisBox.PopulateSuitableItems();
        thisBox.IsEntryMatched = thisBox.DoesEntryMatch();

        //*** Prevent invoking a TextChanged event when also a SuggestionChossen event is fires. This could cause the UI to open a suggestion list
        //*** when setting values programmatically (e.g. editing a transaction)
        if (!thisBox.IsEntryMatched)
        {
            thisBox.TextChanged?.Invoke(thisBox, EventArgs.Empty);
        }
    }

    private void AddPartialMatches(string normalizedText)
    {
        var searchTerms = normalizedText.Split(" ");

        foreach (var item in ItemsSource)
        {
            var normalizedItem = item.ToLower();
            if (searchTerms.All(key => normalizedItem.Contains(key)))
            {
                suitableItems.Add(item);
            }
        }
    }

    private bool DoesEntryMatch()
    {
        return ItemsSource.Contains(MyText);
    }

    private async void InnerASBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            //*** accept the first item in the list. If suitableItemsList contains 'not found' then select first item of ItemsSource.
            if (suitableItems.Count > 0 && suitableItems[0] != loc.GetLocalizedString("ASBox_NoSuitableItems_Msg"))
            {
                innerASBox.Text = suitableItems[0];
                await Task.Delay(10); //*** this little delay solves the issue of the suggestion list staying open
            }
            else if (ItemsSource != null && ItemsSource.Count > 0)
            {
                // in case Enter is pressed immediatly when box gets focus
                innerASBox.Text = ItemsSource[0];
                await Task.Delay(10); //*** this little delay solves the issue of the suggestion list staying open
            }

            IsEntryMatched = DoesEntryMatch();
            var a = innerASBox.Text;
            var b = MyText;

            if (a != b && string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                innerASBox.Text = MyText;
            }
            if (IsEntryMatched)
            {
                innerASBox.IsSuggestionListOpen = false;
                SuggestionChosenOnEnter?.Invoke(this, new SuggestionChosenOnEnterEventArgs(MyText));
            }

            KeyDown?.Invoke(this, e);
        }
    }

    private void InnerASBox_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        innerASBox.IsEnabled = true;

        innerASBox.IsSuggestionListOpen = true;
    }

    private void InnerASBox_SuggestionChosen(object _, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        IsEntryMatched = true;

        SuggestionChosen?.Invoke(this, args);
    }

    private void PopulateSuitableItems()
    {
        suitableItems = [];

        var normalizedText = MyText.ToLower();
        var exactMatch = ItemsSource.FirstOrDefault(item => item.ToLower() == normalizedText);

        if (exactMatch is not null)
        {
            suitableItems.Add(exactMatch);
            MyText = exactMatch;
        }
        else
        {
            AddPartialMatches(normalizedText);
        }

        if (suitableItems.Count == 0)
        {
            suitableItems.Add(loc.GetLocalizedString("ASBox_NoSuitableItems_Msg"));
        }

        innerASBox.ItemsSource = suitableItems;
        IsEntryMatched = ItemsSource.Contains(MyText);
    }

    private void SetBorderColor()
    {
        var color = IsEntryMatched ? Colors.Green : Colors.Red;
        var brush = new SolidColorBrush(color) { Opacity = 0.5 }; // Set opacity to 50%
        innerASBox.BorderBrush = brush;
    }
}