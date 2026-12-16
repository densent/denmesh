# denmesh — техническая документация

Мобильное и десктопное приложение на .NET MAUI для просмотра школьного расписания и домашних заданий из личного кабинета school.mos.ru, а также домашнего виджета расписания для Android.

## Стек и платформы

- **Платформа:** .NET MAUI, целевые фреймворки `net11.0-android`, `net11.0-windows10.0.19041.0`, `net11.0-ios`, `net11.0-maccatalyst`.
- **Язык:** C# с nullable-контекстом, интерфейс на XAML.
- **Внешние зависимости:** `Microsoft.Maui.Controls`, `Microsoft.Extensions.Logging.Debug`; сторонних библиотек и ORM нет.
- **Хранение:** локальные файлы (профиль и кэш расписания), без базы данных.
- **Сеть:** прямой HTTP-доступ к API `https://school.mos.ru` через `HttpClient`.

Оформление — тёмная тема с фиолетовым акцентом (`#A98BFF`), карточками, бейджами и скруглёнными формами. Палитра и стили вынесены в `Resources/Styles/Colors.xaml` и `Resources/Styles/Styles.xaml`, локальные ресурсы страниц — в их XAML.

## Структура проекта

```
denmesh/
├─ denmesh.csproj              проект MAUI, ресурсы и настройки сборки
├─ MauiProgram.cs              конфигурация MAUI и шрифтов
├─ App.xaml(.cs)               выбор стартовой страницы (профиль или AppShell)
├─ AppShell.xaml               оболочка с единственным маршрутом MainPage
├─ MainPage.xaml(.cs)          основной экран: расписание, ДЗ, навигация
├─ Pages/
│  ├─ ProfileSetupPage.xaml(.cs)  ввод и проверка токена
│  ├─ TokenErrorPage.xaml(.cs)    детали ошибки проверки токена
│  └─ LessonDetailsPage.xaml(.cs) карточка урока и его оценок
├─ Models/                     доменные модели и DTO кэша
│  ├─ Lesson.cs                урок, форматирование времени/кабинета/оценок
│  ├─ LessonMark.cs            оценка и её подписи
│  ├─ LessonRow.cs             строка списка уроков для XAML
│  ├─ HomeworkDay.cs           группа заданий на день
│  ├─ WeekDayItem.cs           день в полосе выбора даты
│  └─ WeekDaySchedule.cs       запись дня в week_lessons.json
├─ Services/
│  ├─ MosApiClient.cs          HTTP-клиент API school.mos.ru
│  ├─ ScheduleService.cs       загрузка и сборка недельного расписания
│  ├─ WeekScheduleCache.cs     чтение/запись week_lessons.json
│  ├─ SchedulePaths.cs         пути к файлам профиля и кэша
│  ├─ UserProfileService.cs    чтение/запись user_profile_info.txt
│  ├─ TokenValidationService.cs проверка токена и классификация ошибок
│  └─ HomeWidgetService.cs     кроссплатформенная обёртка виджета
├─ Graphics/RingDrawable.cs    кольцевой индикатор прогресса
├─ Platforms/
│  ├─ Android/                 Activity, виджет, XML-ресурсы виджета
│  ├─ iOS/, MacCatalyst/, Windows/  платформенные точки входа
├─ Resources/                  иконки, сплэш, шрифты OpenSans, стили
└─ Properties/launchSettings.json
```

## Запуск и сборка

Требуется .NET SDK с workload для MAUI (.NET 11).

```powershell
# Сборка под Windows
dotnet build denmesh/denmesh.csproj -f net11.0-windows10.0.19041.0

# Сборка под Android
dotnet build denmesh/denmesh.csproj -f net11.0-android
```

Запуск на Android-эмуляторе или устройстве:

```powershell
dotnet build denmesh/denmesh.csproj -t:Run -f net11.0-android
# Установка на конкретный эмулятор
dotnet build denmesh/denmesh.csproj -f net11.0-android -t:Install "-p:AdbTarget=-s emulator-5554"
```

Для Debug-сборки Android в `denmesh.csproj` отключён Fast Deployment и включён `EmbedAssembliesIntoApk=true`, чтобы Visual Studio не удерживала файлы `obj/` и сборка не падала с ошибкой блокировки.

Перед установкой обновлённого APK на эмулятор при необходимости очищают временные файлы Fast Deployment:

```powershell
adb -s emulator-5554 shell run-as com.companyname.denmesh rm -rf files/.__override__
```

## Архитектура и потоки данных

Приложение использует статические сервисы и code-behind страниц (MVVM-фреймворк не применяется). Навигация — `Shell` для основного экрана и модальные/обычные страницы `NavigationPage` для ввода токена и деталей урока.

### 1. Запуск приложения

`App.CreateWindow` проверяет `UserProfileService.HasValidProfile`:

- профиль с непустым `token` найден → открывается `AppShell` с `MainPage`;
- иначе → открывается `NavigationPage(new ProfileSetupPage())`.

Пользователь вводит токен в `ProfileSetupPage`, `TokenValidationService.ValidateAsync` проверяет его запросом `GET /api/family/web/v1/profile`:

- при успехе токен сохраняется в `user_profile_info.txt`, окно переключается на `AppShell`;
- при ошибке открывается `TokenErrorPage` с кодом, HTTP-статусом и понятным сообщением.

### 2. Загрузка расписания

`ScheduleService.LoadWeekAsync(anyDateInWeek, forceRefresh, ct)`:

1. Определяет понедельник недели (`GetWeekStart`).
2. Читает кэш `week_lessons.json`. Если все 7 дней недели уже есть и `forceRefresh == false`, возвращает неделю из кэша.
3. Читает профиль. Если токена нет — возвращает кэш (с предупреждением) или пустую неделю с ошибкой.
4. Параллельно запрашивает:
   - `GET /api/family/web/v1/profile` — `student_id` и `contingent_guid`;
   - `GET /api/eventcalendar/v1/api/events` — события-уроки за диапазон дат (с `expand=marks,homework,...` и заголовком `X-Mes-Role: student`);
   - `GET /api/family/web/v1/homeworks` — домашние задания (ЦДЗ, вложения, признак выполнения);
   - `GET /api/family/web/v1/marks` — оценки с формой контроля; ошибки этого запроса не критичны.
5. Собирает `Dictionary<DateOnly, List<Lesson>>` на 7 дней: объединяет события с ДЗ по `(дата, subject_id)`, подставляет оценки и формы контроля, «не задано» для пустых заданий.
6. Сохраняет неделю в кэш через `WeekScheduleCache.MergeWeek` (остальные недели в файле сохраняются).

Ошибки API превращаются в пользовательские сообщения в `ScheduleService.DescribeException` (401/403/404/5xx, таймаут, отсутствие сети). Таймаут запроса — 20 секунд; при отмене запроса показываются сохранённые данные, если они есть.

`MainPage` загружает выбранную неделю, домашние задания хранит отдельно для текущей недели. После успешной загрузки вызывается `HomeWidgetService.RequestUpdate()`, чтобы обновить Android-виджет.

### 3. Интерфейс `MainPage`

Разделы перечислены в `enum PageSection`: `Schedule`, `Homework`, `Subjects`, `Profile`.

- **Адаптивная раскладка:** при ширине ≥ 900 px показываются боковой сайдбар и две колонки (уроки + боковая карточка), иначе — нижняя панель из четырёх вкладок и одна колонка.
- **Расписание:** полоса из 7 дней, hero-карточка текущего/следующего/завершённого урока с кольцом прогресса (`RingDrawable`), список уроков с бейджами (ЦДЗ, файлы, ДЗ, отмена/замена), сводка дня с кольцом процента завершённости.
- **Домашние задания:** hero-карточка с прогрессом выполнения за неделю, список дней с заданиями. Показываются только текущая неделя, дни не раньше сегодняшнего и уроки с реальным ДЗ (`HasRealHomework`); прошедшие дни и «не задано» скрываются.
- **Предметы / Профиль:** заглушки «Раздел в разработке».
- **Таймер:** каждые 20 секунд обновляет «живые» части расписания (hero, список, сводку), только если открыт раздел расписания и выбрана сегодняшняя дата.
- **Обновление:** кнопка «Обновить» очищает кэш недели (или перезагружает ДЗ в разделе ДЗ), отменяет предыдущий запрос через `CancellationTokenSource` и версионирование `_loadVersion`.
- **Смена токена:** удаляет файл профиля и возвращает на `ProfileSetupPage`; при неудаче показывает статус.

Клик по уроку открывает `LessonDetailsPage` (модально): предмет, время, кабинет, тип/статус урока, ДЗ, оценки с формой контроля, весом и комментариями.

### 4. Домашний виджет Android

- `ScheduleWidgetProvider` (`AppWidgetProvider`) — точка входа виджета «Расписание»: текущий урок слева, список уроков дня справа, кольцо/полоса прогресса.
- `WidgetSchedule` читает `context.FilesDir/week_lessons.json` (формат тот же, что у кэша приложения, но с более простым DTO) и строит `WidgetState`: выбирает текущий/следующий/последний урок, считает оставшиеся минуты, прогресс, видимые строки (до 4), форматирует кабинет и сокращает названия предметов.
- `ScheduleWidgetProvider.RefreshAll` обновляет все экземпляры виджета; вызывается по действиям `ACTION_APPWIDGET_UPDATE`, `BOOT_COMPLETED`, `TIME_SET`, `TIMEZONE_CHANGED`, `DATE_CHANGED`, по внутренним `REFRESH`/`TICK`, из `MainActivity.OnResume` и из приложения после загрузки расписания (`HomeWidgetService.RequestUpdate`).
- `ScheduleWidgetProvider.ScheduleNextTick` планирует точечное обновление (`TICK`) через `AlarmManager` на начало следующей минуты.
- Закрепление виджета: `HomeWidgetService.TryPinToHomeScreen` → `WidgetBridge.TryPin` (`AppWidgetManager.RequestPinAppWidget` на Android 8+). Также поддерживается запуск `MainActivity` с EXTRA `pin_widget=true`.
- XML-ресурсы виджета: `Platforms/Android/Resources/layout/widget_schedule*.xml`, `drawable/widget_*.xml`, `xml/schedule_widget_info.xml`, `values/colors.xml`, `values/strings.xml`.

На других платформах `HomeWidgetService.IsSupported` возвращает `false`, кнопка виджета скрыта.

## Форматы файлов

Пути определяет `SchedulePaths`: в режиме разработки (рядом с `.csproj`) файлы лежат в папке проекта, в опубликованном приложении — в `FileSystem.AppDataDirectory`.

### `user_profile_info.txt`

Построчный формат `ключ=значение`, пустые строки и строки с `#` игнорируются. Используется ключ `token`:

```
token=eyJ...
```

### `week_lessons.json`

JSON-массив дней, отсортированный по дате; в файле накапливаются все загруженные недели. Запись атомарная: во временный `.tmp` с последующим `File.Move(..., overwrite: true)`.

```json
[
  {
    "date": "2026-12-16",
    "lessons": [
      {
        "subject": "Алгебра",
        "start": "2026-12-16T08:30:00+03:00",
        "finish": "2026-12-16T09:15:00+03:00",
        "room": "Кабинет (205)",
        "cancelled": false,
        "replaced": false,
        "lesson_type": "NORMAL",
        "homework": "№ 12, стр. 45",
        "has_cdz": false,
        "has_attachments": false,
        "is_done": false,
        "marks": [
          {
            "value": "5",
            "comment": "Отличная работа",
            "weight": 2,
            "control_form": "Опрос"
          }
        ]
      }
    ]
  }
]
```

Особенности полей:

- `room` — строка вида «Название (номер)»; `Lesson.RoomText` нормализует её в «каб. 205», «Спортзал · 220» и т. п.;
- `homework` — строка заданий через `; ` или «не задано»;
- `marks[].control_form` — форма контроля оценки (опрос, практическая работа, ЦДЗ и т. п.), может отсутствовать;
- `Lesson` устойчив к отсутствующим/пустым полям и к датам в разных форматах (ISO с offset и без).

Оба runtime-файла, а также `denmesh.csproj.user`, `bin/`, `obj/`, `.vs/` исключены из Git (`.gitignore`).

## Соглашения и ограничения

- Все пользовательские строки, комментарии и документация — на русском языке; даты и числа форматируются через `ru-RU` / `InvariantCulture` там, где это требуется.
- Профиль и кэш — обычные файлы без шифрования; токен хранится в открытом виде, поэтому каталог данных приложения следует считать приватным.
- `ScheduleService.LoadWeekAsync` при `forceRefresh=true` всегда ходит в сеть даже при наличии кэша; при `false` возвращает кэш, если неделя полная.
- Кэш не удаляется автоматически при устаревании: актуальность обеспечивается кнопкой «Обновить» и фоновым обновлением при возврате в приложение.
- Для iOS/MacCatalyst/Windows платформенные файлы оставлены шаблонными; виджет реализован только на Android.
