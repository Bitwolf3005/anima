// Console output on Android goes nowhere; this sends each line to logcat under the tag "Anima" instead.
using System.Text;

namespace Anima.Android;

sealed class LogWriter(bool error) : TextWriter
{
    readonly StringBuilder line = new();

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value)
    {
        lock (line)
        {
            if (value == '\n') Flush();
            else if (value != '\r') line.Append(value);
        }
    }

    public override void Flush()
    {
        lock (line)
        {
            if (line.Length == 0) return;
            if (error) global::Android.Util.Log.Error("Anima", line.ToString());
            else global::Android.Util.Log.Info("Anima", line.ToString());
            line.Clear();
        }
    }
}
