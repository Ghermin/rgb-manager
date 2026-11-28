using System.Globalization;
using System.Text;

namespace RgbManager;

enum Effect { Static, Breathing, Rainbow, Off }

/// <summary>Réglages sauvegardés dans %APPDATA%\RgbManager\settings.ini (format clé=valeur).</summary>
sealed class Settings
{
    public byte R { get; set; } = 255;
    public byte G { get; set; } = 255;
    public byte B { get; set; } = 255;
    public Effect Effect { get; set; } = Effect.Static;
    public int Brightness { get; set; } = 100; // %
    public int Speed { get; set; } = 1;        // 0 lent, 1 moyen, 2 rapide
    public bool Mainboard { get; set; } = true;
    public bool Ram { get; set; } = true;
    public bool Commander { get; set; } = true;
    public bool Keyboard { get; set; } = true;
    // Luminosité propre à chaque appareil (%), multipliée par la luminosité globale (Brightness)
    public int MainboardBrightness { get; set; } = 100;
    public int RamBrightness { get; set; } = 100;
    public int CommanderBrightness { get; set; } = 100;
    public int KeyboardBrightness { get; set; } = 100;

    static string FilePath => Path.Combine(Log.Dir, "settings.ini");

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            string path = FilePath;
            if (!File.Exists(path))
            {
                // Récupère les réglages de l'ancien emplacement (%APPDATA%)
                string legacy = Path.Combine(Log.LegacyDir, "settings.ini");
                if (!File.Exists(legacy)) return FromLedControl() ?? s;
                path = legacy;
                Log.W($"Réglages repris depuis {legacy}");
            }
            foreach (var line in File.ReadAllLines(path))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "R": s.R = byte.Parse(value, CultureInfo.InvariantCulture); break;
                    case "G": s.G = byte.Parse(value, CultureInfo.InvariantCulture); break;
                    case "B": s.B = byte.Parse(value, CultureInfo.InvariantCulture); break;
                    case "Effect": if (Enum.TryParse(value, out Effect e)) s.Effect = e; break;
                    case "Brightness": s.Brightness = Percent(value); break;
                    case "Speed": s.Speed = Compat.Clamp(int.Parse(value, CultureInfo.InvariantCulture), 0, 2); break;
                    case "Mainboard": s.Mainboard = bool.Parse(value); break;
                    case "Ram": s.Ram = bool.Parse(value); break;
                    case "Commander": s.Commander = bool.Parse(value); break;
                    case "Keyboard": s.Keyboard = bool.Parse(value); break;
                    case "MainboardBrightness": s.MainboardBrightness = Percent(value); break;
                    case "RamBrightness": s.RamBrightness = Percent(value); break;
                    case "CommanderBrightness": s.CommanderBrightness = Percent(value); break;
                    case "KeyboardBrightness": s.KeyboardBrightness = Percent(value); break;
                }
            }
        }
        catch (Exception ex)
        {
            Log.W($"Réglages illisibles, valeurs par défaut ({ex.Message})");
            return new Settings();
        }
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            var sb = new StringBuilder();
            sb.AppendLine($"R={R}").AppendLine($"G={G}").AppendLine($"B={B}")
              .AppendLine($"Effect={Effect}").AppendLine($"Brightness={Brightness}").AppendLine($"Speed={Speed}")
              .AppendLine($"Mainboard={Mainboard}").AppendLine($"Ram={Ram}").AppendLine($"Commander={Commander}")
              .AppendLine($"Keyboard={Keyboard}")
              .AppendLine($"MainboardBrightness={MainboardBrightness}").AppendLine($"RamBrightness={RamBrightness}")
              .AppendLine($"CommanderBrightness={CommanderBrightness}").AppendLine($"KeyboardBrightness={KeyboardBrightness}");
            File.WriteAllText(FilePath, sb.ToString());
        }
        catch (Exception ex)
        {
            Log.W($"Impossible d'enregistrer les réglages ({ex.Message})");
        }
    }

    static int Percent(string value) => Compat.Clamp(int.Parse(value, CultureInfo.InvariantCulture), 0, 100);

    public Settings Clone() => (Settings)MemberwiseClone();

    /// <summary>
    /// Premier lancement sur un PC qui utilisait LED Control (fusionné ici) : on reprend sa couleur et ses luminosités
    /// (%APPDATA%\LedControl\settings.json : {"Color": "RRGGBB", "Brightness": n, "KeyboardBrightness": n}).
    /// </summary>
    static Settings FromLedControl()
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LedControl", "settings.json");
            if (!File.Exists(path)) return null;
            var json = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(path));
            var s = new Settings();
            if (json.TryGetValue("Color", out var c) && c is string hex && hex.Length == 6)
            {
                int rgb = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                (s.R, s.G, s.B) = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }
            if (json.TryGetValue("Brightness", out var b)) s.Brightness = Compat.Clamp(Convert.ToInt32(b, CultureInfo.InvariantCulture), 0, 100);
            if (json.TryGetValue("KeyboardBrightness", out var k)) s.KeyboardBrightness = Compat.Clamp(Convert.ToInt32(k, CultureInfo.InvariantCulture), 0, 100);
            Log.W($"Réglages repris de LED Control : couleur {s.R},{s.G},{s.B}, luminosité {s.Brightness} %, clavier {s.KeyboardBrightness} %");
            return s;
        }
        catch (Exception ex)
        {
            Log.W($"Réglages de LED Control illisibles ({ex.Message})");
            return null;
        }
    }

    /// <summary>Luminosité effective d'un appareil (0 à 1) : globale × celle de l'appareil.</summary>
    public double Level(int deviceBrightness) =>
        Compat.Clamp(Brightness, 0, 100) / 100.0 * Compat.Clamp(deviceBrightness, 0, 100) / 100.0;

    /// <summary>Couleur multipliée par la luminosité effective d'un appareil.</summary>
    public (byte R, byte G, byte B) ScaledColor(int deviceBrightness)
    {
        double k = Level(deviceBrightness);
        return ((byte)(R * k), (byte)(G * k), (byte)(B * k));
    }
}

/// <summary>
/// Couleur déjà enregistrée dans la mémoire de chaque appareil (C:\ProgramData\RgbManager\device-memory.ini) :
/// on ne réécrit la flash que si elle change.
/// </summary>
static class DeviceMemory
{
    static readonly object Gate = new();
    static string FilePath => Path.Combine(Log.Dir, "device-memory.ini");

    public static string Get(string device)
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                foreach (var line in File.ReadAllLines(FilePath))
                    if (line.StartsWith(device + "=", StringComparison.Ordinal)) return line.Substring(device.Length + 1).Trim();
            }
            catch { }
            return null;
        }
    }

    public static void Set(string device, string value)
    {
        lock (Gate)
        {
            try
            {
                var lines = File.Exists(FilePath)
                    ? File.ReadAllLines(FilePath).Where(l => !l.StartsWith(device + "=", StringComparison.Ordinal)).ToList()
                    : new List<string>();
                lines.Add($"{device}={value}");
                Directory.CreateDirectory(Log.Dir);
                File.WriteAllLines(FilePath, lines);
            }
            catch (Exception ex)
            {
                Log.W($"Mémoire des appareils : écriture impossible ({ex.Message})");
            }
        }
    }
}
