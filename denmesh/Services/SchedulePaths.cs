namespace denmesh.Services
{
    /// <summary>
    /// Определяет, где лежат user_profile_info.txt, today.json и tomorrow.json.
    /// В режиме разработки это папка проекта, в опубликованном приложении — папка данных.
    /// </summary>
    public static class SchedulePaths
    {
        public static string WorkingDirectory { get; } = ResolveWorkingDirectory();

        public static string ProfileFile => Path.Combine(WorkingDirectory, "user_profile_info.txt");

        public static string TodayFile => Path.Combine(WorkingDirectory, "today.json");

        public static string TomorrowFile => Path.Combine(WorkingDirectory, "tomorrow.json");

        private static string ResolveWorkingDirectory()
        {
            // При запуске из Visual Studio / bin поднимаемся до папки проекта,
            // чтобы сгенерированные файлы было легко найти.
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "denmesh.csproj")))
                    return directory.FullName;

                directory = directory.Parent;
            }

            // Опубликованное приложение: используем папку данных приложения.
            var appData = FileSystem.AppDataDirectory;
            Directory.CreateDirectory(appData);
            return appData;
        }
    }
}
