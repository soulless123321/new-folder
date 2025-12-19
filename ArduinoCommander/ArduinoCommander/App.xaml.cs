using ArduinoCommander;
using System;
using System.Windows;

protected override void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);

    try
    {
        // Глобальная обработка исключений
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        DispatcherUnhandledException += App_DispatcherUnhandledException;

        // Загружаем сохранённую тему ДО создания окон
        ThemeManager.Initialize();

        Utilities.EventLogger.Instance.LogInfo("=== Запуск приложения ===");
    }
    catch (Exception ex)
    {
        // Если не получилось загрузить настройки - запускаем с настройками по умолчанию
        MessageBox.Show($"Приложение запущено с настройками по умолчанию: {ex.Message}",
            "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}