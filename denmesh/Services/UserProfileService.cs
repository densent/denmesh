using System.Text;

namespace denmesh.Services
{
    public sealed record UserProfile(string Token);

    /// <summary>
    /// Чтение и запись файла user_profile_info.txt в формате:
    /// token=...
    /// </summary>
    public static class UserProfileService
    {
        public static bool HasValidProfile => TryLoad(out _);

        public static bool TryLoad(out UserProfile? profile)
        {
            profile = null;

            try
            {
                if (!File.Exists(SchedulePaths.ProfileFile))
                    return false;

                var content = File.ReadAllText(SchedulePaths.ProfileFile, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(content))
                    return false;

                string? token = null;

                foreach (var rawLine in content.Split('\n'))
                {
                    var line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith('#'))
                        continue;

                    var separator = line.IndexOf('=');
                    if (separator <= 0)
                        continue;

                    var key = line[..separator].Trim();
                    var value = line[(separator + 1)..].Trim();

                    if (key.Equals("token", StringComparison.OrdinalIgnoreCase))
                        token = value;
                }

                if (string.IsNullOrWhiteSpace(token))
                    return false;

                profile = new UserProfile(token);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void Save(string token)
        {
            Directory.CreateDirectory(SchedulePaths.WorkingDirectory);

            var builder = new StringBuilder();
            builder.Append("token=").Append(token.Trim()).Append('\n');

            File.WriteAllText(
                SchedulePaths.ProfileFile,
                builder.ToString(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        /// <summary>
        /// Удаляет файл с токеном. Возвращает false, если файл удалить не удалось.
        /// </summary>
        public static bool TryDelete()
        {
            try
            {
                if (File.Exists(SchedulePaths.ProfileFile))
                    File.Delete(SchedulePaths.ProfileFile);

                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
