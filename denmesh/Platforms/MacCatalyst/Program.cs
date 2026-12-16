using ObjCRuntime;
using UIKit;

namespace denmesh
{
    public class Program
    {
        // Точка входа приложения.
        static void Main(string[] args)
        {
            // Если нужен другой класс делегата приложения (не AppDelegate),
            // укажите его здесь.
            UIApplication.Main(args, null, typeof(AppDelegate));
        }
    }
}
