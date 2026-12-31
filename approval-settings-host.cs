using System;
using System.IO;
using System.Text;

sealed class Program
{
    static int Main()
    {
        try
        {
            Stream stdin = Console.OpenStandardInput();
            byte[] lenBuf = new byte[4];
            int got = 0;
            while (got < 4)
            {
                int n = stdin.Read(lenBuf, got, 4 - got);
                if (n <= 0) break;
                got += n;
            }
            if (got == 4)
            {
                int len = BitConverter.ToInt32(lenBuf, 0);
                if (len > 0 && len < 1024 * 1024)
                {
                    byte[] body = new byte[len];
                    int read = 0;
                    while (read < len)
                    {
                        int n = stdin.Read(body, read, len - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    SaveMessage(Encoding.UTF8.GetString(body));
                }
            }
        }
        catch
        {
        }

        int minutes;
        bool enabled;
        ReadSettings(out minutes, out enabled);
        string json = "{\"minutes\":" + minutes + ",\"enabled\":" + (enabled ? "true" : "false") + "}";
        byte[] payload = Encoding.UTF8.GetBytes(json);
        Stream stdout = Console.OpenStandardOutput();
        stdout.Write(BitConverter.GetBytes(payload.Length), 0, 4);
        stdout.Write(payload, 0, payload.Length);
        stdout.Flush();
        return 0;
    }

    static void ReadSettings(out int minutes, out bool enabled)
    {
        minutes = 3;
        enabled = true;
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ApprovalNotify",
                "settings.json");
            if (!File.Exists(path)) return;
            string text = File.ReadAllText(path, Encoding.UTF8).Replace(" ", "");
            if (text.IndexOf("\"minutes\":10", StringComparison.Ordinal) >= 0) minutes = 10;
            else if (text.IndexOf("\"minutes\":5", StringComparison.Ordinal) >= 0) minutes = 5;
            if (text.IndexOf("\"enabled\":false", StringComparison.Ordinal) >= 0) enabled = false;
        }
        catch
        {
            minutes = 3;
            enabled = true;
        }
    }

    static void SaveMessage(string json)
    {
        string message = ExtractMessage(json);
        if (message == null) return;
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ApprovalNotify");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "last-message.txt"), message, new UTF8Encoding(false));
        }
        catch
        {
        }
    }

    static string ExtractMessage(string json)
    {
        const string key = "\"message\":";
        int i = json.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        while (i < json.Length && json[i] == ' ') i++;
        if (i >= json.Length || json[i] != '"') return null;
        i++;
        StringBuilder text = new StringBuilder();
        while (i < json.Length)
        {
            char c = json[i++];
            if (c == '"') return text.ToString();
            if (c != '\\' || i >= json.Length)
            {
                text.Append(c);
                continue;
            }
            char n = json[i++];
            if (n == 'n') text.Append('\n');
            else if (n == 'r') text.Append('\r');
            else if (n == 't') text.Append('\t');
            else if (n == 'u' && i + 3 < json.Length)
            {
                int code;
                if (int.TryParse(json.Substring(i, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                    text.Append((char)code);
                i += 4;
            }
            else text.Append(n);
        }
        return text.ToString();
    }
}
