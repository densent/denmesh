using denmesh.Models;

namespace denmesh.Pages
{
    public partial class LessonDetailsPage : ContentPage
    {
        public LessonDetailsPage(Lesson lesson)
        {
            InitializeComponent();
            BindingContext = lesson;
        }

        private async void OnCloseClicked(object? sender, EventArgs e)
        {
            await Navigation.PopModalAsync();
        }

        protected override bool OnBackButtonPressed()
        {
            Dispatcher.Dispatch(async () => await Navigation.PopModalAsync());
            return true;
        }
    }
}
