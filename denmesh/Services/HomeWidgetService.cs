namespace denmesh.Services
{
    /// <summary>
    /// Кроссплатформенная обёртка над домашним виджетом расписания.
    /// Сейчас поддерживается на Android, на остальных платформах методы ничего не делают.
    /// </summary>
    public static class HomeWidgetService
    {
        public static bool IsSupported
        {
            get
            {
#if ANDROID
                return true;
#else
                return false;
#endif
            }
        }

        public static void RequestUpdate()
        {
#if ANDROID
            denmesh.Widgets.WidgetBridge.RequestUpdate();
#endif
        }

        public static bool TryPinToHomeScreen()
        {
#if ANDROID
            return denmesh.Widgets.WidgetBridge.TryPin();
#else
            return false;
#endif
        }
    }
}
