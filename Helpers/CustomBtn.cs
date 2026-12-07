
using Microsoft.UI.Input;

namespace CryptoPortfolioTracker.Helpers
{
    public partial class CustomBtn : AppBarButton
    {
        public CustomBtn()
        {
            this.DefaultStyleKey = typeof(AppBarButton);
            this.ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
        }
    }
}
