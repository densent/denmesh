using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace denmesh
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            // Быстрый способ добавить виджет: запуск с --ez pin_widget true.
            if (Intent?.GetBooleanExtra("pin_widget", false) == true)
                Widgets.WidgetBridge.TryPin();
        }

        protected override void OnResume()
        {
            base.OnResume();

            // После загрузки расписания или возврата из приложения показываем свежие данные.
            Widgets.ScheduleWidgetProvider.RefreshAll(this);
        }
    }
}
