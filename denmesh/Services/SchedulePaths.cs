namespace denmesh.Services
{
    /// <summary>
    /// Определяет, где лежат limesh.py, error_checker.py, user_profile_info.txt,
    /// today.json и tomorrow.json. В режиме разработки это папка проекта,
    /// в опубликованном приложении — папка данных приложения.
    /// </summary>
    public static class SchedulePaths
    {
        private const string ScriptFileName = "limesh.py";
        private const string ErrorCheckerFileName = "error_checker.py";

        private static readonly string[] BundledScripts =
        {
            ScriptFileName,
            ErrorCheckerFileName
        };

        public static string WorkingDirectory { get; } = ResolveWorkingDirectory();

        public static string ProfileFile => Path.Combine(WorkingDirectory, "user_profile_info.txt");

        public static string TodayFile => Path.Combine(WorkingDirectory, "today.json");

        public static string TomorrowFile => Path.Combine(WorkingDirectory, "tomorrow.json");

        public static string ScriptFile => Path.Combine(WorkingDirectory, ScriptFileName);

        public static string ErrorCheckerFile => Path.Combine(WorkingDirectory, ErrorCheckerFileName);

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

            foreach (var fileName in BundledScripts)
            {
                var bundledScript = Path.Combine(AppContext.BaseDirectory, fileName);
                var targetScript = Path.Combine(appData, fileName);

                if (File.Exists(bundledScript) && !File.Exists(targetScript))
                {
                    try
                    {
                        File.Copy(bundledScript, targetScript);
                    }
                    catch
                    {
                        // Если скопировать не удалось, ниже вернём путь рядом с exe.
                    }
                }
            }

            var allInAppData = BundledScripts.All(
                fileName => File.Exists(Path.Combine(appData, fileName)));
            if (allInAppData)
                return appData;

            var allBesideExe = BundledScripts.All(
                fileName => File.Exists(Path.Combine(AppContext.BaseDirectory, fileName)));
            if (allBesideExe)
                return AppContext.BaseDirectory;

            return appData;
        }
    }
}
