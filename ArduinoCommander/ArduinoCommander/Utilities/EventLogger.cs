using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;

namespace ArduinoCommander.Utilities
{
    public class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public string Message { get; set; }
        public string Type { get; set; } // INFO, WARNING, ERROR, SUCCESS
        public Color Color { get; set; }

        public LogEntry(string message, string type = "INFO")
        {
            Timestamp = DateTime.Now;
            Message = message;
            Type = type;

            // Устанавливаем цвет по типу
            switch (type)
            {
                case "SUCCESS":
                    Color = Color.FromRgb(76, 175, 80); // Зеленый
                    break;
                case "WARNING":
                    Color = Color.FromRgb(255, 193, 7); // Желтый
                    break;
                case "ERROR":
                    Color = Color.FromRgb(244, 67, 54); // Красный
                    break;
                default:
                    Color = Color.FromRgb(33, 150, 243); // Синий (INFO)
                    break;
            }
        }

        public override string ToString() => $"[{Timestamp:HH:mm:ss}] [{Type}] {Message}";
    }

    public class EventLogger
    {
        // Потокобезопасный синглтон через Lazy<T>
        private static readonly Lazy<EventLogger> _lazyInstance =
            new Lazy<EventLogger>(() => new EventLogger());

        public static EventLogger Instance => _lazyInstance.Value;

        public ObservableCollection<LogEntry> Logs { get; private set; }
        private readonly object _logsLock = new object();

        public event Action<LogEntry> LogAdded;

        private const int MAX_LOG_ENTRIES = 1000;

        private EventLogger()
        {
            Logs = new ObservableCollection<LogEntry>();

            // Создаем коллекцию в UI потоке
            if (Application.Current?.Dispatcher != null)
            {
                Logs = new ObservableCollection<LogEntry>();
            }
        }

        public void Log(string message, string type = "INFO")
        {
            var entry = new LogEntry(message, type);

            lock (_logsLock)
            {
                // Ограничиваем количество записей
                if (Logs.Count >= MAX_LOG_ENTRIES)
                {
                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        if (Logs.Count > 0) Logs.RemoveAt(0);
                    });
                }

                // Добавляем в UI потоке
                Application.Current?.Dispatcher?.Invoke(() =>
                {
                    Logs.Add(entry);
                });

                LogAdded?.Invoke(entry);
            }

            // Вывод в консоль для отладки
            System.Diagnostics.Debug.WriteLine(entry.ToString());
        }

        public void LogInfo(string message) => Log(message, "INFO");
        public void LogSuccess(string message) => Log(message, "SUCCESS");
        public void LogWarning(string message) => Log(message, "WARNING");
        public void LogError(string message) => Log(message, "ERROR");

        public void Clear()
        {
            lock (_logsLock)
            {
                Application.Current?.Dispatcher?.Invoke(() =>
                {
                    Logs.Clear();
                });
                LogInfo("Лог очищен");
            }
        }

        public int GetLogCount()
        {
            lock (_logsLock)
            {
                return Logs.Count;
            }
        }
    }
}