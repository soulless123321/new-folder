using Newtonsoft.Json;
using System;
using System.IO;
using System.Windows;
using System.Xml;

namespace ArduinoCommander
{
    public enum ThemeType
    {
        Dark,
        Light
    }

    public static class ThemeManager
    {
        private static ThemeType _currentTheme = ThemeType.Dark;
        private const string SETTINGS_FILE = "app_settings.json";

        public static ThemeType CurrentTheme => _currentTheme;
        public static event Action<ThemeType> ThemeChanged;

        public static void ApplyTheme(ThemeType theme)
        {
            if (_currentTheme == theme) return;

            _currentTheme = theme;

            try
            {
                var app = Application.Current;
                if (app == null) return;

                // Загружаем тему
                string themePath = theme == ThemeType.Dark
                    ? "/Themes/DarkTheme.xaml"
                    : "/Themes/LightTheme.xaml";

                var uri = new Uri(themePath, UriKind.Relative);
                var themeDict = new ResourceDictionary { Source = uri };

                // Очищаем и добавляем новую тему
                app.Resources.MergedDictionaries.Clear();
                app.Resources.MergedDictionaries.Add(themeDict);

                // Обновляем главное окно
                if (app.MainWindow != null && app.MainWindow is MainWindow mainWindow)
                {
                    mainWindow.Resources.MergedDictionaries.Clear();
                    mainWindow.Resources.MergedDictionaries.Add(themeDict);
                }

                SaveSettingsToFile();
                ThemeChanged?.Invoke(theme);

                Utilities.EventLogger.Instance.LogInfo($"Тема изменена: {(theme == ThemeType.Dark ? "🌙 Тёмная" : "☀️ Светлая")}");
            }
            catch (Exception ex)
            {
                Utilities.EventLogger.Instance.LogError($"Ошибка применения темы: {ex.Message}");
            }
        }

        public static void ToggleTheme()
        {
            ApplyTheme(_currentTheme == ThemeType.Dark ? ThemeType.Light : ThemeType.Dark);
        }

        public static void Initialize()
        {
            LoadSettingsFromFile();
            ApplyTheme(_currentTheme);
        }

        // Класс для хранения всех настроек
        private class AppSettings
        {
            public string Theme { get; set; } = "Dark";
            public string LastCOMPort { get; set; } = "";
            public int LastBaudRate { get; set; } = 9600;
            public int LastVolume { get; set; } = 15;
        }

        private static void LoadSettingsFromFile()
        {
            try
            {
                if (File.Exists(SETTINGS_FILE))
                {
                    var json = File.ReadAllText(SETTINGS_FILE);
                    var settings = JsonConvert.DeserializeObject<AppSettings>(json);

                    if (settings != null && Enum.TryParse(settings.Theme, out ThemeType theme))
                    {
                        _currentTheme = theme;
                    }
                }
            }
            catch (Exception ex)
            {
                Utilities.EventLogger.Instance.LogWarning($"Не удалось загрузить настройки: {ex.Message}");
                _currentTheme = ThemeType.Dark;
            }
        }

        private static void SaveSettingsToFile()
        {
            try
            {
                var settings = new AppSettings
                {
                    Theme = _currentTheme.ToString(),
                    // Можно добавить сохранение других настроек
                };

                var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
                File.WriteAllText(SETTINGS_FILE, json);
            }
            catch (Exception ex)
            {
                Utilities.EventLogger.Instance.LogWarning($"Не удалось сохранить настройки: {ex.Message}");
            }
        }

        // Метод для сохранения других настроек (например, COM-порта)
        public static void SaveCOMPort(string port)
        {
            try
            {
                AppSettings settings;

                if (File.Exists(SETTINGS_FILE))
                {
                    var json = File.ReadAllText(SETTINGS_FILE);
                    settings = JsonConvert.DeserializeObject<AppSettings>(json) ?? new AppSettings();
                }
                else
                {
                    settings = new AppSettings();
                }

                settings.LastCOMPort = port;
                var jsonNew = JsonConvert.SerializeObject(settings, Formatting.Indented);
                File.WriteAllText(SETTINGS_FILE, jsonNew);
            }
            catch { }
        }

        // Метод для загрузки последнего COM-порта
        public static string LoadLastCOMPort()
        {
            try
            {
                if (File.Exists(SETTINGS_FILE))
                {
                    var json = File.ReadAllText(SETTINGS_FILE);
                    var settings = JsonConvert.DeserializeObject<AppSettings>(json);
                    return settings?.LastCOMPort ?? "";
                }
            }
            catch { }
            return "";
        }
    }
}