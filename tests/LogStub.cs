// The tests build the card code without the windows, so the log it writes to is replaced by this.
namespace OpenAE5
{
    static class AppLog
    {
        public static bool Debugging { get { return false; } }
        public static void Debug(string message) { }
    }
}
