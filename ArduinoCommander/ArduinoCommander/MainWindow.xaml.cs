using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ArduinoCommander.Services;
using ArduinoCommander.Utilities;

namespace ArduinoCommander
{
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private readonly ArduinoService _arduinoService = new ArduinoService();
        private ObservableCollection<string> _availablePorts = new ObservableCollection<string>();
        private ScrollViewer _logScrollViewer;
        private bool _isVolumeProgrammaticChange = false;

        public ObservableCollection<string> AvailablePorts
        {
            get => _availablePorts;
            set { _availablePorts = value; OnPropertyChanged(); }
        }

        public ObservableCollection<LogEntry> Logs => EventLogger.Instance.Logs;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;

            // ПЕРВОЕ: Инициализация темы
            ThemeManager.Initialize();

            // ВТОРОЕ: Подписка на события темы
            ThemeManager.ThemeChanged += OnThemeChanged;

            // ТРЕТЬЕ: Установка состояния переключателя
            UpdateThemeToggleButton();

            // ЧЕТВЕРТОЕ: Остальная инициализация
            InitializeComponents();

            EventLogger.Instance.LogInfo("🚀 Приложение Arduino Commander запущено.");
        }

        private void InitializeComponents()
        {
            LogsList.ItemsSource = Logs;
            ComPortComboBox.ItemsSource = AvailablePorts;

            _arduinoService.OnStatusMessage += HandleArduinoStatusMessage;
            _arduinoService.OnDataReceived += HandleArduinoDataReceived;

            EventLogger.Instance.LogAdded += HandleLogAdded;

            RefreshPortsList();
            InitializeTracks();
            SetupEventHandlers();

            Loaded += (s, e) => FindLogScrollViewer();
        }

        #region Управление темой
        private void OnThemeChanged(ThemeType theme)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // Мгновенное обновление переключателя
                UpdateThemeToggleButton();

                // ПЕРЕИНИЦИАЛИЗАЦИЯ динамических элементов
                ReinitializeThemeDependentControls();

                EventLogger.Instance.LogInfo($"Тема изменена: {(theme == ThemeType.Dark ? "🌙 Тёмная" : "☀️ Светлая")}");
            }), DispatcherPriority.Render);
        }

        private void ThemeToggleButton_Checked(object sender, RoutedEventArgs e)
        {
            ThemeManager.ApplyTheme(ThemeType.Dark); // Убрали второй параметр
        }

        private void ThemeToggleButton_Unchecked(object sender, RoutedEventArgs e)
        {
            ThemeManager.ApplyTheme(ThemeType.Light); // Убрали второй параметр
        }

        private void UpdateThemeToggleButton()
        {
            if (ThemeToggle != null)
            {
                ThemeToggle.IsChecked = ThemeManager.CurrentTheme == ThemeType.Dark;
                ThemeToggle.Content = ThemeManager.CurrentTheme == ThemeType.Dark
                    ? "🌙 Тёмная"
                    : "☀️ Светлая";
            }
        }

        private void ReinitializeThemeDependentControls()
        {
            // 1. Пересоздаём треки (самые проблемные элементы)
            if (TracksPanel != null)
            {
                TracksPanel.Children.Clear();
                InitializeTracks();
            }

            // 2. Обновляем цвет фона у основных Border элементов
            UpdateBorderBackgrounds();

            // 3. Обновляем цвет текста
            UpdateTextColors();

            // 4. Принудительное обновление UI
            this.InvalidateVisual();
            this.UpdateLayout();
        }

        private void UpdateBorderBackgrounds()
        {
            // Находим все Border элементы и обновляем их фон
            var borders = FindVisualChildren<Border>(this);
            foreach (var border in borders)
            {
                // Пропускаем специальные элементы
                if (border.Name == "ConnectionProgress" || border.Name == "ThemeToggle")
                    continue;

                // Обновляем фон, если он установлен через ресурсы
                if (border.Background is SolidColorBrush brush &&
                    (brush.Color == ((Color)FindResource("CardColor")) ||
                     brush.Color == ((Color)FindResource("HeaderColor")) ||
                     brush.Color == ((Color)FindResource("BackgroundColor"))))
                {
                    var newBrush = border.TryFindResource(border.Background == FindResource("CardBrush") ? "CardBrush" :
                                                          border.Background == FindResource("HeaderBrush") ? "HeaderBrush" :
                                                          "BackgroundBrush") as Brush;
                    if (newBrush != null)
                    {
                        border.Background = newBrush;
                    }
                }
            }
        }

        private void UpdateTextColors()
        {
            // Обновляем цвет текста у всех TextBlock
            var textBlocks = FindVisualChildren<TextBlock>(this);
            foreach (var textBlock in textBlocks)
            {
                if (textBlock.Foreground is SolidColorBrush brush)
                {
                    var newBrush = textBlock.TryFindResource(textBlock.Foreground == FindResource("TextPrimaryBrush") ? "TextPrimaryBrush" :
                                                            textBlock.Foreground == FindResource("TextSecondaryBrush") ? "TextSecondaryBrush" :
                                                            "TextPrimaryBrush") as Brush;
                    if (newBrush != null)
                    {
                        textBlock.Foreground = newBrush;
                    }
                }
            }
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject depObj) where T : DependencyObject
        {
            if (depObj == null) yield break;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
            {
                var child = VisualTreeHelper.GetChild(depObj, i);
                if (child is T t)
                {
                    yield return t;
                }

                foreach (T childOfChild in FindVisualChildren<T>(child))
                {
                    yield return childOfChild;
                }
            }
        }
        #endregion

        #region Обработчики подключения
        private async void BtnRefreshPorts_Click(object sender, RoutedEventArgs e)
        {
            await Task.Run(() => RefreshPortsList());
        }

        private async void BtnConnect_Click(object sender, RoutedEventArgs e)
        {
            await ConnectToArduinoAsync();
        }

        private void BtnDisconnect_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.Disconnect();
            UpdateConnectionUI(false);
            EventLogger.Instance.LogInfo("🔌 Отключено от Arduino");
        }
        #endregion

        #region Обработчики управления плеером
        private void TrackButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is int trackNum)
            {
                NowPlayingText.Text = $"Трек {trackNum:D3}";
                _arduinoService.PlayTrack(trackNum);
                EventLogger.Instance.LogInfo($"🎵 Воспроизводится трек {trackNum:D3}");
            }
        }

        private void BtnPlay_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.Play();
            EventLogger.Instance.LogInfo("▶ Воспроизведение");
        }

        private void BtnPause_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.Pause();
            EventLogger.Instance.LogInfo("⏸ Пауза");
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.Stop();
            EventLogger.Instance.LogInfo("⏹ Остановка");
        }

        private void BtnNext_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.Next();
            EventLogger.Instance.LogInfo("⏭ Следующий трек");
        }

        private void BtnPrev_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.Previous();
            EventLogger.Instance.LogInfo("⏮ Предыдущий трек");
        }

        private void BtnTest_Click(object sender, RoutedEventArgs e)
        {
            EventLogger.Instance.LogInfo("🔊 Отправка тестового звука...");
            _arduinoService.TestSound();
        }

        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            _arduinoService.ResetPlayer();
            EventLogger.Instance.LogInfo("🔄 Сброс плеера");
        }
        #endregion

        #region Обработчики громкости
        private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (VolumeText != null && !_isVolumeProgrammaticChange)
            {
                int volume = (int)e.NewValue;
                VolumeText.Text = volume.ToString();
                _arduinoService.SetVolume(volume);
                EventLogger.Instance.LogInfo($"🔊 Громкость: {volume}/30");
            }
        }

        private void BtnVolumeDown_Click(object sender, RoutedEventArgs e)
        {
            if (VolumeSlider.Value > VolumeSlider.Minimum)
            {
                VolumeSlider.Value--;
            }
        }

        private void BtnVolumeUp_Click(object sender, RoutedEventArgs e)
        {
            if (VolumeSlider.Value < VolumeSlider.Maximum)
            {
                VolumeSlider.Value++;
            }
        }
        #endregion

        #region Обработчики логов
        private void BtnClearLogs_Click(object sender, RoutedEventArgs e)
        {
            EventLogger.Instance.Clear();
            UpdateLogStatus();
        }

        private void BtnAutoScroll_Checked(object sender, RoutedEventArgs e)
        {
            if (_logScrollViewer != null && BtnAutoScroll.IsChecked == true)
            {
                _logScrollViewer.ScrollToEnd();
            }
        }
        #endregion

        #region Вспомогательные методы
        private void RefreshPortsList()
        {
            Dispatcher.Invoke(() =>
            {
                AvailablePorts.Clear();
                foreach (var port in _arduinoService.GetAvailablePorts())
                    AvailablePorts.Add(port);

                EventLogger.Instance.LogInfo($"🔍 Найдено {AvailablePorts.Count} COM-порт(ов).");
            });
        }

        private async Task ConnectToArduinoAsync()
        {
            if (ComPortComboBox.SelectedItem == null)
            {
                MessageBox.Show("Сначала выберите COM-порт из списка.", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                EventLogger.Instance.LogWarning("Попытка подключения без выбора порта");
                return;
            }

            string selectedPort = ComPortComboBox.SelectedItem.ToString();

            // СОХРАНЯЕМ ВЫБРАННЫЙ ПОРТ
            ThemeManager.SaveCOMPort(selectedPort);
            Dispatcher.Invoke(() =>
            {
                ConnectionProgress.Visibility = Visibility.Visible;
                StatusText.Text = "Подключение...";
                BtnConnect.IsEnabled = false;
            });

            try
            {
                bool success = await _arduinoService.ConnectAsync(selectedPort);

                Dispatcher.Invoke(() =>
                {
                    ConnectionProgress.Visibility = Visibility.Collapsed;

                    if (success)
                    {
                        UpdateConnectionUI(true);
                        EventLogger.Instance.LogSuccess($"✅ Успешно подключено к {selectedPort}");
                    }
                    else
                    {
                        UpdateConnectionUI(false);
                        EventLogger.Instance.LogError($"❌ Ошибка подключения к {selectedPort}");
                        BtnConnect.IsEnabled = true;
                    }
                });
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    ConnectionProgress.Visibility = Visibility.Collapsed;
                    UpdateConnectionUI(false);
                    EventLogger.Instance.LogError($"❌ Исключение при подключении: {ex.Message}");
                    BtnConnect.IsEnabled = true;
                });
            }
        }

        private void UpdateConnectionUI(bool isConnected)
        {
            StatusText.Text = isConnected ? "✅ ПОДКЛЮЧЕНО" : "🔴 НЕ ПОДКЛЮЧЕНО";
            StatusText.Foreground = isConnected ? Brushes.LimeGreen : Brushes.Red;
            BtnConnect.IsEnabled = !isConnected;
            BtnDisconnect.IsEnabled = isConnected;
        }

        private void HandleArduinoStatusMessage(string message)
        {
            Dispatcher.Invoke(() =>
            {
                if (message.Contains("❌") || message.Contains("Ошибка"))
                    EventLogger.Instance.LogError(message);
                else if (message.Contains("⚠️") || message.Contains("предупреждение"))
                    EventLogger.Instance.LogWarning(message);
                else if (message.Contains("✅") || message.Contains("Успешно"))
                    EventLogger.Instance.LogSuccess(message);
                else
                    EventLogger.Instance.LogInfo(message);
            });
        }

        private void HandleArduinoDataReceived(string data)
        {
            Dispatcher.Invoke(() =>
            {
                if (data.Contains("[Трек]"))
                {
                    try
                    {
                        var parts = data.Split('#');
                        if (parts.Length > 1)
                        {
                            string trackNum = parts[1].Trim();
                            NowPlayingText.Text = $"Трек {trackNum.PadLeft(3, '0')}";
                        }
                    }
                    catch { }
                }
                else if (data.Contains("[Громкость]"))
                {
                    try
                    {
                        var parts = data.Split('/');
                        if (parts.Length > 0)
                        {
                            string volStr = parts[0].Replace("[Громкость]", "").Trim();
                            if (int.TryParse(volStr, out int volume))
                            {
                                _isVolumeProgrammaticChange = true;
                                VolumeSlider.Value = volume;
                                VolumeText.Text = volume.ToString();
                                _isVolumeProgrammaticChange = false;
                            }
                        }
                    }
                    catch { }
                }

                EventLogger.Instance.LogInfo(data);
            });
        }

        private void HandleLogAdded(LogEntry entry)
        {
            Dispatcher.Invoke(() =>
            {
                UpdateLogStatus();

                if (_logScrollViewer != null && BtnAutoScroll?.IsChecked == true)
                {
                    _logScrollViewer.ScrollToEnd();
                }
            });
        }

        private void UpdateLogStatus()
        {
            if (LogStatus != null)
                LogStatus.Text = $"Записей: {EventLogger.Instance.GetLogCount()}";
        }

        private void FindLogScrollViewer()
        {
            if (_logScrollViewer == null)
            {
                _logScrollViewer = FindVisualChild<ScrollViewer>(LogsList);
            }
        }

        private T FindVisualChild<T>(DependencyObject obj) where T : DependencyObject
        {
            if (obj == null) return null;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(obj); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(obj, i);

                if (child is T result)
                    return result;

                T childOfChild = FindVisualChild<T>(child);
                if (childOfChild != null)
                    return childOfChild;
            }
            return null;
        }

        private void InitializeTracks()
        {
            TracksPanel.Children.Clear();

            // Получаем стили один раз
            var cardStyle = TryFindResource("CardStyle") as Style;
            var modernButtonStyle = TryFindResource("ModernButton") as Style;
            var cardBrush = (Brush)TryFindResource("CardBrush");
            var textPrimaryBrush = (Brush)TryFindResource("TextPrimaryBrush");
            var primaryBrush = (Brush)TryFindResource("PrimaryBrush");

            for (int i = 1; i <= 50; i++)
            {
                // Вариант 1: С использованием стиля CardStyle
                var trackBorder = new Border
                {
                    Margin = new Thickness(0, 0, 0, 5),
                    Padding = new Thickness(10),
                    CornerRadius = new CornerRadius(3)
                };

                // Если стиль найден - применяем, иначе используем обычный фон
                if (cardStyle != null)
                {
                    trackBorder.Style = cardStyle;
                }
                else
                {
                    trackBorder.Background = cardBrush;
                }

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });

                var numberText = new TextBlock
                {
                    Text = i.ToString("D3"),
                    Foreground = textPrimaryBrush,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Grid.SetColumn(numberText, 0);
                grid.Children.Add(numberText);

                var titleText = new TextBlock
                {
                    Text = $"Трек {i:D3}",
                    Foreground = textPrimaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                };
                Grid.SetColumn(titleText, 1);
                grid.Children.Add(titleText);

                var playButton = new Button
                {
                    Content = "▶ Воспр.",
                    Background = (Brush)TryFindResource("PrimaryBrush"), // ЯВНО из темы
                    Style = (Style)TryFindResource("ModernButton"),
                    Foreground = Brushes.White,
                    Padding = new Thickness(10, 5, 10, 5),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = i,
                    ToolTip = $"Воспроизвести трек {i:D3}"
                };

                // Применяем стиль ModernButton если он найден
                if (modernButtonStyle != null)
                {
                    playButton.Style = modernButtonStyle;
                }

                playButton.Click += TrackButton_Click;
                Grid.SetColumn(playButton, 2);
                grid.Children.Add(playButton);

                trackBorder.Child = grid;
                TracksPanel.Children.Add(trackBorder);
            }

            TracksInfo.Text = "Загружено треков: 50";
            EventLogger.Instance.LogInfo("Загружено 50 треков");
        }

        private void SetupEventHandlers()
        {
            VolumeSlider.ValueChanged += VolumeSlider_ValueChanged;

            Closed += (s, e) =>
            {
                ThemeManager.ThemeChanged -= OnThemeChanged;
                _arduinoService.Dispose();
                EventLogger.Instance.LogInfo("📴 Приложение закрыто");
            };
        }
        #endregion

        #region INotifyPropertyChanged
        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        #endregion
    }
}