namespace denmesh.Pages
{
    public partial class TokenErrorPage : ContentPage
    {
        public TokenErrorPage(string code, int? statusCode, string title, string message)
        {
            InitializeComponent();

            TitleLabel.Text = string.IsNullOrWhiteSpace(title)
                ? "Ошибка проверки токена"
                : title;

            CodeLabel.Text = statusCode is not null
                ? $"Код ошибки: {statusCode} ({code})"
                : $"Код ошибки: {code}";

            MessageLabel.Text = message;
        }

        private async void OnBackClicked(object? sender, EventArgs e)
        {
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync();
                return;
            }

            if (Window is not null)
                Window.Page = new NavigationPage(new ProfileSetupPage());
        }
    }
}
