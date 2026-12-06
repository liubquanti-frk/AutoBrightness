using System.Text.Json;

namespace AutoBrightness;

public sealed class Settings
{
    public bool Enabled { get; set; } = true;

    // Діапазони яскравості, %
    public int LaptopMin { get; set; } = 5;
    public int LaptopMax { get; set; } = 100;
    public int ExternalMin { get; set; } = 0;
    public int ExternalMax { get; set; } = 100;

    // Ручна поправка, % (додається до розрахованого значення)
    public int Offset { get; set; } = 0;

    // Як часто оновлювати, хв
    public int IntervalMinutes { get; set; } = 10;

    // Радіація (Вт/м²), яка вважається "максимально світло" — ясний полудень ≈ 700–900
    public double MaxRadiation { get; set; } = 700;

    // Не чіпати яскравість, якщо зміна менша за це значення, %
    public int MinChange { get; set; } = 3;

    // Координати: останні отримані від Windows, або задані вручну
    public bool ManualLocation { get; set; } = false;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoBrightness");
    public static readonly string FilePath = Path.Combine(Dir, "settings.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* пошкоджений файл — беремо типові значення */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }
}
