using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace NotchHub;

enum Sky { Sun, Moon, SunCloud, MoonCloud, Cloud, Fog, Drizzle, Rain, Snow, Storm }
sealed record Slot(string Label, Sky Sky, int High, int? Low);
sealed record Forecast(int Temp, int Feels, int Humidity, int Wind, Sky Sky, string Summary, int High, int Low, List<Slot> Hours, List<Slot> Days);

/// Open-Meteo, no key needed.
static class Weather
{
    public static Forecast? Now { get; private set; }
    public static bool Failed { get; private set; }
    public static string Problem { get; private set; } = "";
    public static List<City> Results { get; private set; } = [];
    public static event Action? Changed;
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static Timer? timer;

    public static void Start() => timer = new Timer(_ => Ui.Post(Refresh), null, TimeSpan.Zero, TimeSpan.FromMinutes(20));

    public static void Choose(City c)
    {
        Settings.Current.City = c; Settings.Save();
        Results = []; Now = null;
        Refresh();
    }

    public static async void Refresh()
    {
        var c = Settings.Current.City;
        Forecast? f = null; var problem = "";
        try
        {
            var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={c.Lat}&longitude={c.Lon}")
                + "&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day"
                + "&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min"
                + "&wind_speed_unit=ms&timezone=auto&forecast_days=6";
            f = Parse(await http.GetStringAsync(url).ConfigureAwait(false));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { problem = e.GetType().Name + ": " + e.Message; }
        Ui.Post(() =>
        {
            if (c != Settings.Current.City) return;
            Failed = f is null; Problem = problem;
            // At sign-in the network is often not up yet, so do not wait for the next full round.
            timer?.Change(TimeSpan.FromSeconds(Failed ? 30 : 1200), TimeSpan.FromMinutes(20));
            if (f is not null) Now = f;
            Changed?.Invoke();
        });
    }

    public static Forecast Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        JsonElement cur = doc.RootElement.GetProperty("current"), hourly = doc.RootElement.GetProperty("hourly"), daily = doc.RootElement.GetProperty("daily");
        static int I(JsonElement e) => e.ValueKind == JsonValueKind.Number ? (int)Math.Round(e.GetDouble(), MidpointRounding.AwayFromZero) : 0;

        var now = cur.GetProperty("time").GetString()!;
        var times = hourly.GetProperty("time").EnumerateArray().Select(t => t.GetString()!).ToList();
        // ISO local times compare correctly as strings.
        var from = Math.Max(0, times.FindIndex(t => string.CompareOrdinal(t, now) > 0));
        var hours = new List<Slot>();
        for (var k = from; k < Math.Min(from + 12, times.Count); k += 2)
            hours.Add(new(times[k][^5..], Describe(I(hourly.GetProperty("weather_code")[k]), I(hourly.GetProperty("is_day")[k]) == 1).Item1, I(hourly.GetProperty("temperature_2m")[k]), null));

        string[] names = ["Yak", "Du", "Se", "Cho", "Pay", "Ju", "Sha"];
        JsonElement max = daily.GetProperty("temperature_2m_max"), min = daily.GetProperty("temperature_2m_min");
        var days = daily.GetProperty("time").EnumerateArray().Select((d, k) => new Slot(
            k == 0 ? "Bugun" : names[(int)DateTime.ParseExact(d.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayOfWeek],
            Describe(I(daily.GetProperty("weather_code")[k]), true).Item1, I(max[k]), I(min[k]))).ToList();

        var (sky, text) = Describe(I(cur.GetProperty("weather_code")), I(cur.GetProperty("is_day")) == 1);
        return new(I(cur.GetProperty("temperature_2m")), I(cur.GetProperty("apparent_temperature")), I(cur.GetProperty("relative_humidity_2m")),
            I(cur.GetProperty("wind_speed_10m")), sky, text, I(max[0]), I(min[0]), hours, days);
    }

    public static async void Search(string q)
    {
        List<City> found = [];
        if (q.Trim().Length > 1)
            try
            {
                using var doc = JsonDocument.Parse(await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=3&language=en&name=" + Uri.EscapeDataString(q.Trim())).ConfigureAwait(false));
                found = ParseCities(doc.RootElement);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        Ui.Post(() => { Results = found; Changed?.Invoke(); });
    }

    public static List<City> ParseCities(JsonElement root)
    {
        if (!root.TryGetProperty("results", out var list)) return [];
        static string? S(JsonElement e, string n) => e.TryGetProperty(n, out var v) ? v.GetString() : null;
        return list.EnumerateArray().Select(p => new City
        {
            Name = S(p, "name") ?? "", Region = S(p, "country") ?? S(p, "admin1") ?? "",
            Lat = p.GetProperty("latitude").GetDouble(), Lon = p.GetProperty("longitude").GetDouble(),
        }).ToList();
    }

    public static (Sky, string) Describe(int code, bool day) => code switch
    {
        0 => (day ? Sky.Sun : Sky.Moon, "Ochiq havo"),
        1 or 2 => (day ? Sky.SunCloud : Sky.MoonCloud, "Biroz bulutli"),
        45 or 48 => (Sky.Fog, "Tuman"),
        >= 51 and <= 57 => (Sky.Drizzle, "Mayda yomg'ir"),
        (>= 61 and <= 67) or (>= 80 and <= 82) => (Sky.Rain, "Yomg'ir"),
        (>= 71 and <= 77) or 85 or 86 => (Sky.Snow, "Qor"),
        >= 95 and <= 99 => (Sky.Storm, "Momaqaldiroq"),
        _ => (Sky.Cloud, "Bulutli"),
    };
}
