using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using denmesh.Models;

namespace denmesh.Services
{
    /// <summary>
    /// Хранит расписание в week_lessons.json.
    /// Файл содержит дни из всех уже загруженных недель, отсортированные по дате.
    /// </summary>
    public static class WeekScheduleCache
    {
        private static readonly object Sync = new();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static Dictionary<DateOnly, List<Lesson>> Load()
        {
            lock (Sync)
            {
                return LoadCore();
            }
        }

        /// <summary>
        /// Полностью удаляет файл кэша расписания.
        /// </summary>
        public static void Clear()
        {
            lock (Sync)
            {
                try
                {
                    var path = SchedulePaths.WeekFile;

                    if (File.Exists(path))
                        File.Delete(path);

                    var temporaryPath = path + ".tmp";
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch
                {
                    // Если файл занят, следующая загрузка перезапишет его.
                }
            }
        }

        public static bool IsCompleteWeek(
            IReadOnlyDictionary<DateOnly, List<Lesson>> days,
            DateOnly weekStart)
        {
            for (var i = 0; i < 7; i++)
            {
                if (!days.ContainsKey(weekStart.AddDays(i)))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Добавляет или обновляет дни выбранной недели, сохраняя остальные недели.
        /// </summary>
        public static void MergeWeek(
            DateOnly weekStart,
            IReadOnlyDictionary<DateOnly, List<Lesson>> weekDays)
        {
            lock (Sync)
            {
                var days = LoadCore();

                for (var i = 0; i < 7; i++)
                {
                    var date = weekStart.AddDays(i);
                    days[date] = weekDays.TryGetValue(date, out var lessons)
                        ? lessons.ToList()
                        : new List<Lesson>();
                }

                SaveCore(days);
            }
        }

        private static Dictionary<DateOnly, List<Lesson>> LoadCore()
        {
            var days = new Dictionary<DateOnly, List<Lesson>>();

            try
            {
                if (!File.Exists(SchedulePaths.WeekFile))
                    return days;

                var json = File.ReadAllText(SchedulePaths.WeekFile, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return days;

                var entries = JsonSerializer.Deserialize<List<WeekDaySchedule>>(json, JsonOptions);
                if (entries is null)
                    return days;

                foreach (var entry in entries)
                {
                    days[entry.Date] = entry.Lessons ?? new List<Lesson>();
                }
            }
            catch
            {
                // Повреждённый кэш не должен мешать загрузке расписания.
            }

            return days;
        }

        private static void SaveCore(IReadOnlyDictionary<DateOnly, List<Lesson>> days)
        {
            try
            {
                var entries = days
                    .OrderBy(pair => pair.Key)
                    .Select(pair => new WeekDaySchedule
                    {
                        Date = pair.Key,
                        Lessons = pair.Value
                    })
                    .ToList();

                var json = JsonSerializer.Serialize(entries, JsonOptions);

                var path = SchedulePaths.WeekFile;
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var temporaryPath = path + ".tmp";
                File.WriteAllText(
                    temporaryPath,
                    json,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                File.Move(temporaryPath, path, overwrite: true);
            }
            catch
            {
                // Кэш не критичен для работы приложения.
            }
        }
    }
}
