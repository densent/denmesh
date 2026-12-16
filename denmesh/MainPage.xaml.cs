using System.Globalization;
using denmesh.Graphics;
using denmesh.Models;
using denmesh.Pages;
using denmesh.Services;
using Microsoft.Maui.Dispatching;
using MauiPath = Microsoft.Maui.Controls.Shapes.Path;

namespace denmesh
{
    public partial class MainPage : ContentPage
    {
        private enum PageSection
        {
            Schedule,
            Homework,
            Subjects,
            Profile
        }

        private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

        private static readonly Color AccentColor = Color.FromArgb("#A98BFF");
        private static readonly Color AccentSoftColor = Color.FromArgb("#201936");
        private static readonly Color TextPrimaryColor = Color.FromArgb("#F6F5FA");
        private static readonly Color TextSecondaryColor = Color.FromArgb("#A8A5B4");
        private static readonly Color TextMutedColor = Color.FromArgb("#706E7E");
        private static readonly Color DangerColor = Color.FromArgb("#FF7A7A");
        private static readonly Color WarningColor = Color.FromArgb("#E7B45C");

        private readonly RingDrawable _heroRing = new();
        private readonly RingDrawable _dayRing = new();

        private DateOnly _today;
        private DateOnly _weekStart;
        private DateOnly _selectedDate;

        private IReadOnlyDictionary<DateOnly, List<Lesson>> _weekDays =
            new Dictionary<DateOnly, List<Lesson>>();

        private DateOnly _homeworkWeekStart;
        private IReadOnlyDictionary<DateOnly, List<Lesson>> _homeworkDays =
            new Dictionary<DateOnly, List<Lesson>>();
        private int _homeworkTotal;
        private int _homeworkDone;

        private bool _loadedOnce;
        private bool _isWide;
        private PageSection _section = PageSection.Schedule;
        private CancellationTokenSource? _loadCts;
        private int _loadVersion;
        private int _lastLiveStamp = -1;
        private IDispatcherTimer? _clockTimer;

        public MainPage()
        {
            InitializeComponent();

            WidgetButton.IsVisible = HomeWidgetService.IsSupported;

            HeroRing.Drawable = _heroRing;
            DayRing.Drawable = _dayRing;

            _heroRing.TrackColor = Color.FromArgb("#2A2634");
            _heroRing.ProgressColor = AccentColor;
            _heroRing.StrokeWidth = 6f;

            _dayRing.TrackColor = Color.FromArgb("#26232F");
            _dayRing.ProgressColor = AccentColor;
            _dayRing.StrokeWidth = 5f;

            _today = DateOnly.FromDateTime(DateTime.Today);
            _weekStart = ScheduleService.GetWeekStart(_today);
            _selectedDate = _today;
            _homeworkWeekStart = _weekStart;

            ApplyAdaptiveLayout(force: true);
            UpdateWeekUi();
            ApplySection();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            EnsureClockTimer();

            if (_loadedOnce)
            {
                RefreshLiveParts();
                return;
            }

            _loadedOnce = true;
            await ShowWeekAsync(_weekStart, selectedOffset: null);
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            _clockTimer?.Stop();
        }

        private void OnPageSizeChanged(object? sender, EventArgs e)
        {
            ApplyAdaptiveLayout();
        }

        private void OnPreviousWeekClicked(object? sender, EventArgs e)
        {
            _ = ShowWeekAsync(
                _weekStart.AddDays(-7),
                selectedOffset: GetSelectedOffset());
        }

        private void OnNextWeekClicked(object? sender, EventArgs e)
        {
            _ = ShowWeekAsync(
                _weekStart.AddDays(7),
                selectedOffset: GetSelectedOffset());
        }

        private async void OnRefreshClicked(object? sender, EventArgs e)
        {
            if (_section == PageSection.Homework)
            {
                await RefreshHomeworkAsync();
                return;
            }

            _loadCts?.Cancel();
            WeekScheduleCache.Clear();

            // Пока загружается свежая неделя, старые данные не показываем.
            _weekDays = new Dictionary<DateOnly, List<Lesson>>();
            if (_homeworkWeekStart == _weekStart)
                _homeworkDays = new Dictionary<DateOnly, List<Lesson>>();
            _lastLiveStamp = -1;
            UpdateWeekUi();

            await RefreshWeekAsync(_weekStart);
        }

        private void OnWidgetClicked(object? sender, EventArgs e)
        {
            if (HomeWidgetService.TryPinToHomeScreen())
                SetStatus("Выберите место на главном экране для виджета", isError: false);
            else
                SetStatus(
                    "Добавьте виджет «Расписание» через меню главного экрана.",
                    isError: false,
                    isWarning: true);
        }

        private void OnChangeTokenClicked(object? sender, EventArgs e)
        {
            _loadCts?.Cancel();
            _loadCts = null;
            _loadVersion++;
            SetBusy(false);
            _clockTimer?.Stop();

            if (!UserProfileService.TryDelete())
            {
                SetStatus("Не удалось удалить файл токена.", isError: true);
                return;
            }

            if (Window is not null)
                Window.Page = new NavigationPage(new ProfileSetupPage());
        }

        private void OnDayClicked(object? sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: DateOnly date })
                return;

            if (date < _weekStart || date > _weekStart.AddDays(6))
                return;

            if (_selectedDate == date)
                return;

            _selectedDate = date;
            _lastLiveStamp = -1;
            UpdateWeekUi();
        }

        private async void OnLessonClicked(object? sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: Lesson lesson })
                return;

            await Navigation.PushModalAsync(new LessonDetailsPage(lesson));
        }

        private void OnNavScheduleClicked(object? sender, EventArgs e) =>
            ShowSection(PageSection.Schedule);

        private void OnNavHomeworkClicked(object? sender, EventArgs e) =>
            ShowSection(PageSection.Homework);

        private void OnNavSubjectsClicked(object? sender, EventArgs e) =>
            ShowSection(PageSection.Subjects);

        private void OnNavProfileClicked(object? sender, EventArgs e) =>
            ShowSection(PageSection.Profile);

        private void ShowSection(PageSection section)
        {
            if (_section == section)
                return;

            _section = section;
            ApplySection();
        }

        private void ApplySection()
        {
            var isSchedule = _section == PageSection.Schedule;
            var isHomework = _section == PageSection.Homework;

            ScheduleSection.IsVisible = isSchedule;
            HomeworkSection.IsVisible = isHomework;
            SubjectsSection.IsVisible = _section == PageSection.Subjects;
            ProfileSection.IsVisible = _section == PageSection.Profile;

            ActionsPanel.IsVisible = isSchedule || isHomework;
            StatusPanel.IsVisible = isSchedule || isHomework;
            WidgetButton.IsVisible = HomeWidgetService.IsSupported && isSchedule;

            UpdateHeaderText();
            UpdateNavVisuals();

            if (isHomework)
                _ = ShowHomeworkAsync();

            _ = ContentScroll.ScrollToAsync(0, 0, false);
        }

        private void UpdateHeaderText()
        {
            switch (_section)
            {
                case PageSection.Homework:
                    PageTitle.Text = "Домашние задания";
                    PageSubtitle.Text = BuildHomeworkSubtitle();
                    break;

                case PageSection.Subjects:
                    PageTitle.Text = "Предметы";
                    PageSubtitle.Text = "Раздел в разработке";
                    break;

                case PageSection.Profile:
                    PageTitle.Text = "Профиль";
                    PageSubtitle.Text = "Раздел в разработке";
                    break;

                default:
                    PageTitle.Text = "Расписание";
                    PageSubtitle.Text = BuildDateSubtitle();
                    break;
            }
        }

        private void UpdateNavVisuals()
        {
            SetSidebarNav(
                NavScheduleBg,
                NavScheduleIcon,
                NavScheduleLabel,
                _section == PageSection.Schedule);

            SetSidebarNav(
                NavHomeworkBg,
                NavHomeworkIcon,
                NavHomeworkLabel,
                _section == PageSection.Homework);

            SetSidebarNav(
                NavSubjectsBg,
                NavSubjectsIcon,
                NavSubjectsLabel,
                _section == PageSection.Subjects);

            SetSidebarNav(
                NavProfileBg,
                NavProfileIcon,
                NavProfileLabel,
                _section == PageSection.Profile);

            SetTab(
                TabScheduleBg,
                TabScheduleIcon,
                TabScheduleLabel,
                _section == PageSection.Schedule);

            SetTab(
                TabHomeworkBg,
                TabHomeworkIcon,
                TabHomeworkLabel,
                _section == PageSection.Homework);

            SetTab(
                TabSubjectsBg,
                TabSubjectsIcon,
                TabSubjectsLabel,
                _section == PageSection.Subjects);

            SetTab(
                TabProfileBg,
                TabProfileIcon,
                TabProfileLabel,
                _section == PageSection.Profile);
        }

        private static void SetSidebarNav(Border background, MauiPath icon, Label label, bool selected)
        {
            background.BackgroundColor = selected ? Color.FromArgb("#1A1430") : Colors.Transparent;
            icon.Stroke = selected ? TextPrimaryColor : TextSecondaryColor;
            label.TextColor = selected ? TextPrimaryColor : TextSecondaryColor;
            label.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
        }

        private static void SetTab(Border background, MauiPath icon, Label label, bool selected)
        {
            background.BackgroundColor = selected ? Color.FromArgb("#19122C") : Colors.Transparent;
            icon.Stroke = selected ? AccentColor : TextMutedColor;
            label.TextColor = selected ? AccentColor : TextMutedColor;
            label.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
        }

        private void ApplyAdaptiveLayout(bool force = false)
        {
            var fallbackWidth = DeviceInfo.Idiom == DeviceIdiom.Desktop ? 1200 : 400;
            var width = Width > 0 ? Width : fallbackWidth;
            var wide = width >= 900;

            if (!force && wide == _isWide)
                return;

            _isWide = wide;

            Sidebar.IsVisible = wide;
            BottomNav.IsVisible = !wide;

            RootGrid.ColumnDefinitions[0].Width = wide
                ? new GridLength(232)
                : new GridLength(0);

            if (wide)
            {
                ContentColumns.ColumnDefinitions.Clear();
                ContentColumns.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(1.55, GridUnitType.Star)
                });
                ContentColumns.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });

                ContentColumns.RowDefinitions.Clear();
                ContentColumns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                Grid.SetRow(LessonsColumn, 0);
                Grid.SetColumn(LessonsColumn, 0);
                Grid.SetRow(SideColumn, 0);
                Grid.SetColumn(SideColumn, 1);

                Header.Padding = new Thickness(28, 22, 28, 8);
                ContentRoot.Padding = new Thickness(28, 8, 28, 28);

                HeroCard.Padding = new Thickness(22);
                HeroSubject.FontSize = 30;
                HeroSubject.MaxLines = 2;
                HeroRingWrap.WidthRequest = 104;
                HeroRingWrap.HeightRequest = 104;
                HeroRing.WidthRequest = 104;
                HeroRing.HeightRequest = 104;
                HeroRingValue.FontSize = 28;

                RefreshButton.Text = "↻  Обновить";
                ChangeTokenButton.Text = "Токен";
                PageTitle.FontSize = 32;
            }
            else
            {
                ContentColumns.ColumnDefinitions.Clear();
                ContentColumns.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = GridLength.Star
                });

                ContentColumns.RowDefinitions.Clear();
                ContentColumns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                ContentColumns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                Grid.SetRow(LessonsColumn, 0);
                Grid.SetColumn(LessonsColumn, 0);
                Grid.SetRow(SideColumn, 1);
                Grid.SetColumn(SideColumn, 0);

                Header.Padding = new Thickness(18, 16, 18, 6);
                ContentRoot.Padding = new Thickness(16, 4, 16, 24);

                HeroCard.Padding = new Thickness(16);
                HeroSubject.FontSize = 22;
                HeroSubject.MaxLines = 3;
                HeroRingWrap.WidthRequest = 88;
                HeroRingWrap.HeightRequest = 88;
                HeroRing.WidthRequest = 88;
                HeroRing.HeightRequest = 88;
                HeroRingValue.FontSize = 24;

                RefreshButton.Text = "↻";
                ChangeTokenButton.Text = "Токен";
                PageTitle.FontSize = 26;
            }

            HeroRing.Invalidate();
            UpdateNavVisuals();
        }

        private int GetSelectedOffset()
        {
            var offset = _selectedDate.DayNumber - _weekStart.DayNumber;
            return offset is >= 0 and <= 6 ? offset : 0;
        }

        private async Task ShowWeekAsync(
            DateOnly weekStart,
            int? selectedOffset = null)
        {
            var offset = selectedOffset ?? GetSelectedOffset();

            _weekStart = ScheduleService.GetWeekStart(weekStart);
            _selectedDate = _weekStart.AddDays(offset);

            var cached = ScheduleService.TryGetCachedWeek(_weekStart);

            if (cached is not null)
            {
                // Неделя уже загружалась ранее — берём её из файла без повторного запроса.
                _loadCts?.Cancel();
                _loadCts = null;
                _loadVersion++;
                SetBusy(false);

                ApplyWeek(cached);
                SetStatus("Показано из кэша", isError: false);
                return;
            }

            // Сразу показываем выбранную неделю, пока данные загружаются.
            _weekDays = new Dictionary<DateOnly, List<Lesson>>();
            UpdateWeekUi();

            await RefreshWeekAsync(_weekStart);
        }

        private Task RefreshWeekAsync(DateOnly weekStart) =>
            LoadWeekCoreAsync(
                weekStart,
                "Загружаем неделю…",
                () => _weekStart == weekStart,
                ApplyWeek);

        private async Task LoadWeekCoreAsync(
            DateOnly weekStart,
            string busyStatus,
            Func<bool> isStillCurrent,
            Action<WeekScheduleResult> onLoaded)
        {
            _loadCts?.Cancel();

            var cts = new CancellationTokenSource();
            _loadCts = cts;
            var version = ++_loadVersion;

            SetBusy(true, busyStatus);

            try
            {
                var result = await ScheduleService.LoadWeekAsync(
                    weekStart,
                    forceRefresh: true,
                    cts.Token);

                if (version != _loadVersion || !isStillCurrent())
                    return;

                onLoaded(result);
                ApplyLoadStatus(result);
            }
            catch (OperationCanceledException)
            {
                // Новый запрос уже заменил текущий.
            }
            catch (Exception ex)
            {
                if (version == _loadVersion)
                    SetStatus($"Ошибка: {ex.Message}", isError: true);
            }
            finally
            {
                if (ReferenceEquals(_loadCts, cts))
                {
                    _loadCts = null;
                    SetBusy(false);
                }

                cts.Dispose();
            }
        }

        private void ApplyLoadStatus(WeekScheduleResult result)
        {
            if (!string.IsNullOrWhiteSpace(result.Error))
            {
                SetStatus(result.Error!, isError: true);
            }
            else if (!string.IsNullOrWhiteSpace(result.Warning))
            {
                SetStatus(result.Warning!, isError: false, isWarning: true);
            }
            else
            {
                SetStatus($"Обновлено в {DateTime.Now:HH:mm}", isError: false);
            }
        }

        private void ApplyWeek(WeekScheduleResult result)
        {
            _weekDays = result.Days;
            _lastLiveStamp = -1;

            if (result.WeekStart == ScheduleService.GetWeekStart(_today))
            {
                _homeworkWeekStart = result.WeekStart;
                _homeworkDays = result.Days;
            }

            UpdateWeekUi();

            if (_section == PageSection.Homework)
                UpdateHomeworkUi();

            // Свежие данные сразу попадают на домашний экран.
            HomeWidgetService.RequestUpdate();
        }

        private void UpdateWeekUi()
        {
            WeekRangeLabel.Text = FormatWeekRange(
                _weekStart,
                _weekStart.AddDays(6));

            var days = new List<WeekDayItem>(7);

            for (var i = 0; i < 7; i++)
            {
                var date = _weekStart.AddDays(i);

                days.Add(new WeekDayItem(
                    date,
                    Capitalize(date.ToString("ddd", RussianCulture)),
                    date.Day.ToString(CultureInfo.InvariantCulture),
                    date == _selectedDate,
                    date == _today));
            }

            BindableLayout.SetItemsSource(DayStrip, days);

            var lessons = GetSelectedLessons();

            UpdateDayHeader(lessons);
            UpdateHero(lessons);
            UpdateLessonList(lessons);
            UpdateDaySummary(lessons);
            UpdateHeaderText();
        }

        private void RefreshLiveParts()
        {
            var lessons = GetSelectedLessons();

            UpdateHero(lessons);
            UpdateLessonList(lessons);
            UpdateDaySummary(lessons);
        }

        private async Task ShowHomeworkAsync()
        {
            var weekStart = ScheduleService.GetWeekStart(_today);

            if (_homeworkWeekStart == weekStart
                && WeekScheduleCache.IsCompleteWeek(_homeworkDays, weekStart))
            {
                UpdateHomeworkUi();
                return;
            }

            _homeworkWeekStart = weekStart;

            if (_weekStart == weekStart && WeekScheduleCache.IsCompleteWeek(_weekDays, weekStart))
            {
                _homeworkDays = _weekDays;
                UpdateHomeworkUi();
                SetStatus("Домашние задания на неделю", isError: false);
                return;
            }

            var cached = ScheduleService.TryGetCachedWeek(weekStart);
            if (cached is not null)
            {
                _homeworkDays = cached.Days;

                if (_weekStart == weekStart && !WeekScheduleCache.IsCompleteWeek(_weekDays, weekStart))
                {
                    _weekDays = cached.Days;
                    _lastLiveStamp = -1;
                    UpdateWeekUi();
                }

                UpdateHomeworkUi();
                SetStatus("Показано из кэша", isError: false);
                return;
            }

            _homeworkDays = new Dictionary<DateOnly, List<Lesson>>();
            UpdateHomeworkUi();

            await RefreshHomeworkAsync();
        }

        private Task RefreshHomeworkAsync()
        {
            var weekStart = ScheduleService.GetWeekStart(_today);
            _homeworkWeekStart = weekStart;

            return LoadWeekCoreAsync(
                weekStart,
                "Загружаем домашние задания…",
                () => _homeworkWeekStart == weekStart,
                result =>
                {
                    _homeworkDays = result.Days;

                    if (_weekStart == weekStart
                        && !WeekScheduleCache.IsCompleteWeek(_weekDays, weekStart))
                    {
                        _weekDays = result.Days;
                        _lastLiveStamp = -1;
                        UpdateWeekUi();
                    }

                    UpdateHomeworkUi();
                });
        }

        private void UpdateHomeworkUi()
        {
            var weekStart = _homeworkWeekStart;
            var weekEnd = weekStart.AddDays(6);

            HomeworkWeekRangeLabel.Text = FormatWeekRange(weekStart, weekEnd);

            var groups = new List<HomeworkDay>();
            var firstVisibleDay = _today > weekStart ? _today : weekStart;

            for (var date = firstVisibleDay; date <= weekEnd; date = date.AddDays(1))
            {
                if (!_homeworkDays.TryGetValue(date, out var dayLessons))
                    continue;

                var tasks = dayLessons
                    .Where(lesson => lesson.HasRealHomework)
                    .OrderBy(lesson => lesson.StartMoment)
                    .ToList();

                if (tasks.Count == 0)
                    continue;

                groups.Add(new HomeworkDay(
                    date,
                    GetHomeworkDayTitle(date),
                    FormatDate(date),
                    $"{tasks.Count} {Plural(tasks.Count, "задание", "задания", "заданий")}",
                    tasks));
            }

            _homeworkTotal = groups.Sum(group => group.Lessons.Count);
            _homeworkDone = groups.Sum(group => group.Lessons.Count(lesson => lesson.IsDone));

            BindableLayout.SetItemsSource(HomeworkDaysList, groups);
            HomeworkDaysList.IsVisible = groups.Count > 0;
            HomeworkEmptyCard.IsVisible = groups.Count == 0;

            var remaining = _homeworkTotal - _homeworkDone;

            HomeworkHeroCount.Text = _homeworkTotal.ToString(CultureInfo.InvariantCulture);
            HomeworkHeroCountUnit.Text = _homeworkTotal == 1 ? "ЗАДАНИЕ" : "ЗАДАНИЙ";
            HomeworkHeroProgress.Progress = _homeworkTotal == 0
                ? 0
                : _homeworkDone / (double)_homeworkTotal;

            if (_homeworkTotal == 0)
            {
                HomeworkHeroEyebrow.Text = "ДОМАШНИЕ ЗАДАНИЯ НА НЕДЕЛЮ";
                HomeworkHeroTitle.Text = "На эту неделю заданий нет";
                HomeworkHeroSubtitle.Text = "Можно отдохнуть.";
                HomeworkEmptyTitle.Text = "Заданий нет";
                HomeworkEmptyText.Text = "На оставшиеся дни недели домашних заданий нет.";
            }
            else if (remaining == 0)
            {
                HomeworkHeroEyebrow.Text = "ВСЁ ВЫПОЛНЕНО";
                HomeworkHeroTitle.Text = "Все задания выполнены";
                HomeworkHeroSubtitle.Text = $"{_homeworkDone} из {_homeworkTotal} выполнено";
            }
            else
            {
                HomeworkHeroEyebrow.Text = "ОСТАЛОСЬ НА НЕДЕЛЮ";
                HomeworkHeroTitle.Text =
                    $"Осталось {remaining} {Plural(remaining, "задание", "задания", "заданий")}";
                HomeworkHeroSubtitle.Text = $"{_homeworkDone} из {_homeworkTotal} выполнено";
            }

            UpdateHeaderText();
        }

        private string BuildHomeworkSubtitle()
        {
            var weekStart = ScheduleService.GetWeekStart(_today);

            if (_homeworkWeekStart != weekStart
                || !WeekScheduleCache.IsCompleteWeek(_homeworkDays, weekStart))
            {
                return "Загрузка…";
            }

            var range = FormatShortWeekRange(weekStart, weekStart.AddDays(6));
            var remaining = _homeworkTotal - _homeworkDone;

            if (_homeworkTotal == 0)
                return $"{range} · заданий нет";

            if (remaining == 0)
                return $"{range} · всё выполнено";

            return $"{range} · осталось {remaining} {Plural(remaining, "задание", "задания", "заданий")}";
        }

        private string GetHomeworkDayTitle(DateOnly date)
        {
            if (date == _today)
                return "Сегодня";

            if (date == _today.AddDays(1))
                return "Завтра";

            return Capitalize(date.ToString("dddd", RussianCulture));
        }

        private List<Lesson> GetSelectedLessons() =>
            _weekDays.TryGetValue(_selectedDate, out var lessons)
                ? lessons
                : new List<Lesson>();

        private void UpdateDayHeader(IReadOnlyList<Lesson> lessons)
        {
            LessonsSectionTitle.Text = _selectedDate == _today
                ? "Расписание на сегодня"
                : $"Расписание · {FormatDate(_selectedDate)}";

            LessonsCountLabel.Text = lessons.Count == 0
                ? "нет уроков"
                : $"{lessons.Count} {Plural(lessons.Count, "урок", "урока", "уроков")}";
        }

        private void UpdateLessonList(IReadOnlyList<Lesson> lessons)
        {
            var now = GetNow();
            var rows = new List<LessonRow>(lessons.Count);

            for (var i = 0; i < lessons.Count; i++)
            {
                var lesson = lessons[i];
                var isCurrent = _selectedDate == _today && IsLessonNow(lesson, now);

                rows.Add(new LessonRow(lesson, i + 1, isCurrent));
            }

            BindableLayout.SetItemsSource(DayList, rows);

            var hasLessons = rows.Count > 0;
            DayList.IsVisible = hasLessons;
            DayEmptyCard.IsVisible = !hasLessons;

            if (!hasLessons)
            {
                DayEmptyTitle.Text = _selectedDate == _today
                    ? "На сегодня занятий нет"
                    : "На этот день занятий нет";

                DayEmptyText.Text = _selectedDate == _today
                    ? "Хороший повод отдохнуть."
                    : "Выберите другой день недели.";
            }
        }

        private void UpdateHero(IReadOnlyList<Lesson> lessons)
        {
            var now = GetNow();

            var timed = lessons
                .Where(lesson => lesson.StartMoment is not null)
                .OrderBy(lesson => lesson.StartMoment)
                .ToList();

            if (lessons.Count == 0)
            {
                SetHeroText(
                    "СВОБОДНЫЙ ДЕНЬ",
                    "Занятий нет",
                    "Выберите другой день",
                    string.Empty,
                    showRoom: false);

                SetHeroRing("0", "УРОКОВ", 0, "На этот день");
                return;
            }

            if (_selectedDate == _today)
            {
                var current = timed.FirstOrDefault(lesson => IsLessonNow(lesson, now));

                if (current is not null)
                {
                    var index = timed.IndexOf(current) + 1;
                    var start = current.StartMoment!.Value;
                    var finish = current.FinishMoment ?? start;
                    var total = Math.Max(1d, (finish - start).TotalMinutes);
                    var elapsed = Math.Clamp((now - start).TotalMinutes, 0d, total);
                    var remaining = Math.Max(1, (int)Math.Ceiling((finish - now).TotalMinutes));

                    SetHeroText(
                        $"СЕЙЧАС · УРОК {index}",
                        current.Subject,
                        current.TimeText,
                        RoomOrFallback(current),
                        current.HasRoom);

                    SetHeroRing(
                        remaining.ToString(CultureInfo.InvariantCulture),
                        "МИН",
                        elapsed / total,
                        "До конца урока");

                    return;
                }

                var next = timed.FirstOrDefault(lesson => lesson.StartMoment > now);

                if (next is not null)
                {
                    var index = timed.IndexOf(next) + 1;
                    var start = next.StartMoment!.Value;
                    var remaining = Math.Max(1, (int)Math.Ceiling((start - now).TotalMinutes));
                    const double window = 45d;
                    var progress = Math.Clamp(
                        1d - (Math.Min(remaining, window) / window),
                        0.05d,
                        0.95d);

                    SetHeroText(
                        $"СЛЕДУЮЩИЙ УРОК · УРОК {index}",
                        next.Subject,
                        next.TimeText,
                        RoomOrFallback(next),
                        next.HasRoom);

                    SetHeroRing(
                        remaining.ToString(CultureInfo.InvariantCulture),
                        "МИН",
                        progress,
                        "До начала урока");

                    return;
                }

                var last = timed.Count > 0 ? timed[^1] : lessons[^1];

                SetHeroText(
                    "ДЕНЬ ЗАВЕРШЁН",
                    "Уроки закончились",
                    last.TimeText,
                    $"{lessons.Count} {Plural(lessons.Count, "урок", "урока", "уроков")}",
                    showRoom: true);

                SetHeroRing("✓", "ГОТОВО", 1, "До встречи завтра");
                return;
            }

            if (_selectedDate > _today)
            {
                var first = timed.Count > 0 ? timed[0] : lessons[0];

                SetHeroText(
                    "ПЕРВЫЙ УРОК",
                    first.Subject,
                    first.TimeText,
                    RoomOrFallback(first),
                    first.HasRoom);

                SetHeroRing(
                    lessons.Count.ToString(CultureInfo.InvariantCulture),
                    "УРОКОВ",
                    1,
                    "В этот день");

                return;
            }

            var firstPast = timed.Count > 0 ? timed[0] : lessons[0];
            var lastPast = timed.Count > 0 ? timed[^1] : lessons[^1];

            SetHeroText(
                "ИТОГИ ДНЯ",
                "День завершён",
                $"{StartTime(firstPast)} – {EndTime(lastPast)}",
                $"{lessons.Count} {Plural(lessons.Count, "урок", "урока", "уроков")}",
                showRoom: true);

            SetHeroRing(
                lessons.Count.ToString(CultureInfo.InvariantCulture),
                "УРОКОВ",
                1,
                "В этот день");
        }

        private void SetHeroText(
            string eyebrow,
            string subject,
            string time,
            string room,
            bool showRoom)
        {
            HeroEyebrow.Text = eyebrow;
            HeroSubject.Text = subject;
            HeroTime.Text = time;
            HeroRoom.Text = room;
            HeroMetaSeparator.IsVisible = showRoom;
            HeroRoom.IsVisible = showRoom;
        }

        private void SetHeroRing(string value, string unit, double progress, string caption)
        {
            HeroRingValue.Text = value;
            HeroRingUnit.Text = unit;
            HeroRingValue.FontSize = value.Length > 2
                ? (_isWide ? 20 : 18)
                : (_isWide ? 28 : 24);

            _heroRing.Progress = Math.Clamp(progress, 0d, 1d);
            HeroRing.Invalidate();
            HeroRingCaption.Text = caption;
        }

        private void UpdateDaySummary(IReadOnlyList<Lesson> lessons)
        {
            var total = lessons.Count;
            var finished = 0;

            if (total > 0)
            {
                if (_selectedDate < _today)
                {
                    finished = total;
                }
                else if (_selectedDate == _today)
                {
                    var now = GetNow();
                    finished = lessons.Count(lesson =>
                        (lesson.FinishMoment ?? lesson.StartMoment) is { } end
                        && end <= now);
                }
            }

            var progress = total == 0 ? 0d : finished / (double)total;

            _dayRing.Progress = Math.Clamp(progress, 0d, 1d);
            DayRing.Invalidate();
            DayPercentLabel.Text = $"{Math.Round(progress * 100):0}%";

            if (total == 0)
            {
                DaySummaryTitle.Text = "Свободный день";
                DaySummarySubtitle.Text = "Занятий нет";
                DaySummaryNote.Text = "Выберите другой день недели.";
            }
            else if (_selectedDate < _today)
            {
                DaySummaryTitle.Text = "День завершён";
                DaySummarySubtitle.Text =
                    $"{total} {Plural(total, "урок", "урока", "уроков")} позади";
                DaySummaryNote.Text = "Все уроки позади.";
            }
            else if (_selectedDate > _today)
            {
                DaySummaryTitle.Text = "Впереди";
                DaySummarySubtitle.Text =
                    $"{total} {Plural(total, "урок", "урока", "уроков")}";
                DaySummaryNote.Text = "Хорошего дня!";
            }
            else if (finished >= total)
            {
                DaySummaryTitle.Text = "День завершён";
                DaySummarySubtitle.Text = "Все уроки позади";
                DaySummaryNote.Text = "Отличная работа!";
            }
            else
            {
                DaySummaryTitle.Text = "День идёт";
                DaySummarySubtitle.Text =
                    $"{finished} из {total} уроков позади";
                DaySummaryNote.Text = "Отличная работа! Продолжай в том же духе.";
            }
        }

        private void SetBusy(bool isBusy, string? status = null)
        {
            BusyIndicator.IsRunning = isBusy;
            BusyIndicator.IsVisible = isBusy;
            RefreshButton.IsEnabled = !isBusy;

            if (isBusy && !string.IsNullOrWhiteSpace(status))
                SetStatus(status!, isError: false);
        }

        private void SetStatus(string text, bool isError, bool isWarning = false)
        {
            StatusLabel.Text = text;

            var color = isError
                ? DangerColor
                : isWarning
                    ? WarningColor
                    : TextMutedColor;

            StatusLabel.TextColor = color;
            StatusDot.BackgroundColor = color;
        }

        private void EnsureClockTimer()
        {
            if (_clockTimer is null)
            {
                _clockTimer = Dispatcher.CreateTimer();
                _clockTimer.Interval = TimeSpan.FromSeconds(20);
                _clockTimer.Tick += (_, _) => OnClockTick();
            }

            if (!_clockTimer.IsRunning)
                _clockTimer.Start();
        }

        private void OnClockTick()
        {
            if (_section != PageSection.Schedule || _selectedDate != _today)
                return;

            var now = DateTime.Now;
            var stamp = (now.Hour * 60) + now.Minute;

            if (stamp == _lastLiveStamp)
                return;

            _lastLiveStamp = stamp;
            RefreshLiveParts();
        }

        private DateTimeOffset GetNow() => DateTimeOffset.Now;

        private static bool IsLessonNow(Lesson lesson, DateTimeOffset now)
        {
            if (lesson.StartMoment is not { } start)
                return false;

            var finish = lesson.FinishMoment ?? start;
            return start <= now && now < finish;
        }

        private static string StartTime(Lesson lesson) =>
            lesson.StartMoment?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "--:--";

        private static string EndTime(Lesson lesson) =>
            (lesson.FinishMoment ?? lesson.StartMoment)?
                .ToString("HH:mm", CultureInfo.InvariantCulture) ?? "--:--";

        private static string RoomOrFallback(Lesson lesson) =>
            lesson.HasRoom ? Capitalize(lesson.RoomText) : "кабинет не указан";

        private static string BuildDateSubtitle(DateOnly date, DateOnly today)
        {
            var text = Capitalize(date.ToString("dddd, d MMMM", RussianCulture));
            return date == today ? $"{text} · Сегодня" : text;
        }

        private string BuildDateSubtitle() => BuildDateSubtitle(_selectedDate, _today);

        private static string FormatDate(DateOnly date) =>
            date.ToString("d MMMM", RussianCulture);

        private static string FormatShortWeekRange(DateOnly start, DateOnly end)
        {
            if (start.Year == end.Year && start.Month == end.Month)
                return $"{start.Day}–{end.ToString("d MMMM", RussianCulture)}";

            if (start.Year == end.Year)
            {
                return $"{start.ToString("d MMMM", RussianCulture)} – " +
                       end.ToString("d MMMM", RussianCulture);
            }

            return $"{start.ToString("d MMMM yyyy", RussianCulture)} – " +
                   end.ToString("d MMMM yyyy", RussianCulture);
        }

        private static string FormatWeekRange(DateOnly start, DateOnly end)
        {
            if (start.Year != end.Year)
            {
                return $"{start.ToString("d MMMM yyyy", RussianCulture)} — " +
                       end.ToString("d MMMM yyyy", RussianCulture);
            }

            if (start.Month != end.Month)
            {
                return $"{start.ToString("d MMMM", RussianCulture)} — " +
                       end.ToString("d MMMM yyyy", RussianCulture);
            }

            return $"{start.Day}–{end.ToString("d MMMM yyyy", RussianCulture)}";
        }

        private static string Plural(int count, string one, string few, string many)
        {
            var mod10 = count % 10;
            var mod100 = count % 100;

            if (mod10 == 1 && mod100 != 11)
                return one;

            if (mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14)
                return few;

            return many;
        }

        private static string Capitalize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return value;

            return char.ToUpper(value[0], RussianCulture) + value[1..];
        }
    }
}
