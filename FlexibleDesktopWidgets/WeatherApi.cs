using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace DesktopWidgets;

/// <summary>地点検索（Open-Meteo Geocoding）の結果</summary>
public sealed class GeoPlace
{
    public string Name { get; init; } = "";
    public string Region { get; init; } = "";
    public string Country { get; init; } = "";
    public double Latitude { get; init; }
    public double Longitude { get; init; }

    /// <summary>「東京, 東京都, 日本」のような表示用の名前</summary>
    public string Display =>
        string.Join(", ", new[] { Name, Region, Country }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>1日分の予報</summary>
public sealed class DailyForecast
{
    public DateTime Date { get; init; }
    public int Code { get; init; }
    public double Max { get; init; }
    public double Min { get; init; }
    public int PrecipitationChance { get; init; }
}

/// <summary>現在の天気と日別予報</summary>
public sealed class WeatherForecast
{
    public int Code { get; init; }
    public double Temperature { get; init; }
    public int Humidity { get; init; }
    public double WindSpeed { get; init; }
    public List<DailyForecast> Days { get; init; } = new();
}

/// <summary>Open-Meteo API の呼び出しをまとめたもの</summary>
public static class WeatherApi
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        // Nominatim（OpenStreetMap）は識別可能な User-Agent を要求する
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopWidgets/1.0 (weather widget)");
        return client;
    }

    /// <summary>地点名から緯度・経度の候補を検索する</summary>
    public static async Task<IReadOnlyList<GeoPlace>> SearchAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<GeoPlace>();

        // まず Open-Meteo（ローマ字・漢字の地名に強い）。
        // 日本語の「東京」のような表記で見つからない場合は OpenStreetMap で再検索する。
        var places = await SearchOpenMeteoAsync(query);
        return places.Count > 0 ? places : await SearchOpenStreetMapAsync(query);
    }

    private static async Task<IReadOnlyList<GeoPlace>> SearchOpenMeteoAsync(string query)
    {
        var url = "https://geocoding-api.open-meteo.com/v1/search" +
                  $"?name={Uri.EscapeDataString(query.Trim())}&count=6&language=ja&format=json";

        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("results", out var results) ||
            results.ValueKind != JsonValueKind.Array)
            return Array.Empty<GeoPlace>();

        var list = new List<GeoPlace>();
        foreach (var r in results.EnumerateArray())
        {
            list.Add(new GeoPlace
            {
                Name = GetString(r, "name"),
                Region = GetString(r, "admin1"),
                Country = GetString(r, "country"),
                Latitude = GetDouble(r, "latitude"),
                Longitude = GetDouble(r, "longitude"),
            });
        }

        return list;
    }

    private static async Task<IReadOnlyList<GeoPlace>> SearchOpenStreetMapAsync(string query)
    {
        var url = "https://nominatim.openstreetmap.org/search" +
                  $"?q={Uri.EscapeDataString(query.Trim())}&format=jsonv2&limit=6&accept-language=ja";

        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return Array.Empty<GeoPlace>();

        var list = new List<GeoPlace>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            string display = GetString(r, "display_name");
            if (display.Length == 0) continue;

            if (!double.TryParse(GetString(r, "lat"), NumberStyles.Float, Inv, out double lat)) continue;
            if (!double.TryParse(GetString(r, "lon"), NumberStyles.Float, Inv, out double lon)) continue;

            list.Add(new GeoPlace { Name = display, Latitude = lat, Longitude = lon });
        }

        return list;
    }

    /// <summary>指定地点の現在の天気と、指定日数分の日別予報を取得する</summary>
    public static async Task<WeatherForecast> GetForecastAsync(double latitude, double longitude, int days)
    {
        days = Math.Clamp(days, 1, 16);

        var url = "https://api.open-meteo.com/v1/forecast" +
                  $"?latitude={latitude.ToString(Inv)}&longitude={longitude.ToString(Inv)}" +
                  "&current=temperature_2m,relative_humidity_2m,weather_code,wind_speed_10m" +
                  "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
                  $"&timezone=auto&forecast_days={days}";

        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var root = doc.RootElement;
        var current = root.GetProperty("current");
        var daily = root.GetProperty("daily");

        var forecast = new WeatherForecast
        {
            Code = (int)GetDouble(current, "weather_code"),
            Temperature = GetDouble(current, "temperature_2m"),
            Humidity = (int)GetDouble(current, "relative_humidity_2m"),
            WindSpeed = GetDouble(current, "wind_speed_10m"),
        };

        var times = daily.GetProperty("time");
        var codes = daily.GetProperty("weather_code");
        var maxs = daily.GetProperty("temperature_2m_max");
        var mins = daily.GetProperty("temperature_2m_min");
        var precs = daily.TryGetProperty("precipitation_probability_max", out var p) ? p : default;

        int count = times.GetArrayLength();
        for (int i = 0; i < count; i++)
        {
            var date = DateTime.TryParse(times[i].GetString(), Inv, DateTimeStyles.None, out var d)
                ? d
                : DateTime.Today;

            forecast.Days.Add(new DailyForecast
            {
                Date = date,
                Code = codes[i].GetInt32(),
                Max = maxs[i].GetDouble(),
                Min = mins[i].GetDouble(),
                PrecipitationChance = precs.ValueKind == JsonValueKind.Array
                    ? (int)GetDoubleAt(precs, i)
                    : 0,
            });
        }

        return forecast;
    }

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static double GetDouble(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? GetDoubleValue(value) : 0;

    private static double GetDoubleAt(JsonElement array, int index) =>
        index < array.GetArrayLength() ? GetDoubleValue(array[index]) : 0;

    private static double GetDoubleValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var d) ? d : 0;
}
