using Microsoft.UI.Xaml.Markup;

namespace CryptoPortfolioTracker.Helpers;

[MarkupExtensionReturnType(ReturnType = typeof(object))]
public partial class EnumValueExtension : MarkupExtension
{
    public Type Type { get; set; } = typeof(object);

    public string Member { get; set; } = string.Empty;

    protected override object ProvideValue()
    {
        return Enum.Parse(Type, Member);
    }
}
