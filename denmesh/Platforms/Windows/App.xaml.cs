using Microsoft.UI.Xaml;

namespace denmesh.WinUI
{
    /// <summary>
    /// Поведение приложения для Windows, дополняющее базовый класс Application.
    /// </summary>
    public partial class App : MauiWinUIApplication
    {
        /// <summary>
        /// Создаёт единственный экземпляр приложения.
        /// Это первая строка кода, которая выполняется при запуске приложения.
        /// </summary>
        public App()
        {
            this.InitializeComponent();
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }
}
