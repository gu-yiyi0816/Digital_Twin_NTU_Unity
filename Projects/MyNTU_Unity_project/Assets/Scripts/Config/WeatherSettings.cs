using UnityEngine;

[CreateAssetMenu(fileName = "WeatherSettings", menuName = "SmartCampus/Weather Settings", order = 10)]
public class WeatherSettings : ScriptableObject
{
    [Tooltip("和风天气 API Key（QWeather）")] public string qweatherApiKey = "";
}
