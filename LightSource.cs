using System.Globalization;
using System.Text.Json;
using Windows.Devices.Geolocation;

namespace AutoBrightness;

static class LocationService
{
    /// <summary>Координати від служби визначення розташування Windows (null, якщо недоступна).</summary>
    public static async Task<(double lat, double lon)?> GetAsync()
    {
        try
        {
            var access = await Geolocator.RequestAccessAsync();
            if (access != GeolocationAccessStatus.Allowed) return null;

            var g = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
            var pos = await g.GetGeopositionAsync(TimeSpan.FromHours(1), TimeSpan.FromSeconds(20));
            var p = pos.Coordinate.Point.Position;
            return (p.Latitude, p.Longitude);
        }
        catch { return null; }
    }
}

record LightReading(double Radiation, bool FromWeather);

static class LightService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    static LightService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("AutoBrightness/1.0");

    /// <summary>Сонячна радіація (Вт/м²) з Open-Meteo; без інтернету — оцінка за висотою сонця.</summary>
    public static async Task<LightReading> GetAsync(double lat, double lon)
    {
        try
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:0.##}&longitude={1:0.##}&current=shortwave_radiation&timezone=auto",
                lat, lon);
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            double rad = doc.RootElement.GetProperty("current").GetProperty("shortwave_radiation").GetDouble();
            return new LightReading(Math.Max(0, rad), true);
        }
        catch
        {
            return new LightReading(EstimateClearSky(DateTime.UtcNow, lat, lon) * 0.6, false);
        }
    }

    /// <summary>Наближена радіація при ясному небі за висотою сонця (формули NOAA).</summary>
    public static double EstimateClearSky(DateTime utc, double lat, double lon)
    {
        double elev = SolarElevation(utc, lat, lon);
        if (elev <= 0) return 0;
        return 1000 * Math.Pow(Math.Sin(elev * Math.PI / 180), 1.15);
    }

    public static double SolarElevation(DateTime utc, double lat, double lon)
    {
        double hour = utc.TimeOfDay.TotalHours;
        double g = 2 * Math.PI / 365 * (utc.DayOfYear - 1 + (hour - 12) / 24);
        double decl = 0.006918 - 0.399912 * Math.Cos(g) + 0.070257 * Math.Sin(g)
                    - 0.006758 * Math.Cos(2 * g) + 0.000907 * Math.Sin(2 * g)
                    - 0.002697 * Math.Cos(3 * g) + 0.00148 * Math.Sin(3 * g);
        double eqTime = 229.18 * (0.000075 + 0.001868 * Math.Cos(g) - 0.032077 * Math.Sin(g)
                    - 0.014615 * Math.Cos(2 * g) - 0.040849 * Math.Sin(2 * g));
        double trueSolarMin = hour * 60 + eqTime + 4 * lon;
        double ha = (trueSolarMin / 4 - 180) * Math.PI / 180;
        double latR = lat * Math.PI / 180;
        double cosZen = Math.Sin(latR) * Math.Sin(decl) + Math.Cos(latR) * Math.Cos(decl) * Math.Cos(ha);
        return 90 - Math.Acos(Math.Clamp(cosZen, -1, 1)) * 180 / Math.PI;
    }

    /// <summary>Радіація → частка 0..1 за логарифмічною шкалою (око сприймає світло нелінійно).</summary>
    public static double ToLevel(double radiation, double maxRadiation) =>
        Math.Clamp(Math.Log(1 + radiation) / Math.Log(1 + Math.Max(10, maxRadiation)), 0, 1);
}
