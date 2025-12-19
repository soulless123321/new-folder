using System;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ArduinoCommander.Services
{
    public class ArduinoService : IDisposable
    {
        private SerialPort _serialPort;
        private readonly object _serialLock = new object();
        private CancellationTokenSource _cts;

        public event Action<string> OnStatusMessage;
        public event Action<string> OnDataReceived;

        public bool IsConnected => _serialPort?.IsOpen ?? false;
        public string CurrentPortName { get; private set; }

        public string[] GetAvailablePorts() => SerialPort.GetPortNames();

        // Вспомогательный метод для .NET Framework (вместо Math.Clamp)
        private int ClampVolume(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public async Task<bool> ConnectAsync(string portName, int baudRate = 9600)
        {
            try
            {
                Disconnect();

                _cts = new CancellationTokenSource();

                _serialPort = new SerialPort(portName, baudRate)
                {
                    Parity = Parity.None,
                    DataBits = 8,
                    StopBits = StopBits.One,
                    Handshake = Handshake.None,
                    ReadTimeout = 500,
                    WriteTimeout = 500,
                    Encoding = Encoding.ASCII,
                    NewLine = "\n"
                };

                _serialPort.DataReceived += SerialPort_DataReceived;
                _serialPort.Open();

                CurrentPortName = portName;

                OnStatusMessage?.Invoke($"✅ Успешно подключено к {portName}");

                await Task.Delay(1000, _cts.Token);

                SendCommand("STATUS");
                return true;
            }
            catch (OperationCanceledException)
            {
                OnStatusMessage?.Invoke("⚠️ Подключение отменено");
                return false;
            }
            catch (Exception ex)
            {
                OnStatusMessage?.Invoke($"❌ Ошибка подключения к {portName}: {ex.Message}");
                return false;
            }
        }

        public void Disconnect()
        {
            try
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = null;

                lock (_serialLock)
                {
                    if (_serialPort != null)
                    {
                        _serialPort.DataReceived -= SerialPort_DataReceived;

                        if (_serialPort.IsOpen)
                        {
                            _serialPort.Close();
                            OnStatusMessage?.Invoke("🔌 Порт закрыт.");
                        }

                        _serialPort.Dispose();
                        _serialPort = null;
                    }
                }
            }
            catch (Exception ex)
            {
                OnStatusMessage?.Invoke($"⚠️ Ошибка при отключении: {ex.Message}");
            }
            finally
            {
                CurrentPortName = null;
            }
        }

        public bool SendCommand(string command)
        {
            if (!IsConnected || string.IsNullOrWhiteSpace(command))
            {
                OnStatusMessage?.Invoke("⚠️ Не подключено к Arduino.");
                return false;
            }

            lock (_serialLock)
            {
                try
                {
                    _serialPort.WriteLine(command);
                    OnStatusMessage?.Invoke($"📤 Отправлено: {command}");
                    return true;
                }
                catch (Exception ex)
                {
                    OnStatusMessage?.Invoke($"❌ Ошибка отправки '{command}': {ex.Message}");
                    return false;
                }
            }
        }

        private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                if (_serialPort == null || !_serialPort.IsOpen) return;

                string rawData = _serialPort.ReadExisting();
                if (!string.IsNullOrWhiteSpace(rawData))
                {
                    string formattedData = ParseArduinoResponse(rawData);
                    OnDataReceived?.Invoke(formattedData);
                }
            }
            catch (Exception ex)
            {
                OnStatusMessage?.Invoke($"⚠️ Ошибка чтения данных: {ex.Message}");
            }
        }

        private string ParseArduinoResponse(string rawResponse)
        {
            var lines = rawResponse.Trim().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new System.Text.StringBuilder();

            foreach (var line in lines)
            {
                string cleanLine = line.Trim();

                if (cleanLine.StartsWith("STATUS:"))
                    result.AppendLine($"[Статус] {cleanLine.Substring(7)}");
                else if (cleanLine.StartsWith("TRACK:"))
                {
                    string trackNum = cleanLine.Substring(6);
                    result.AppendLine($"[Трек] #{trackNum.PadLeft(3, '0')}");
                }
                else if (cleanLine.StartsWith("VOLUME:"))
                    result.AppendLine($"[Громкость] {cleanLine.Substring(7)}/30");
                else
                    result.AppendLine($"[Сообщение] {cleanLine}");
            }
            return result.ToString().Trim();
        }

        // Команды управления
        public bool PlayTrack(int number) => SendCommand($"PLAY:{number:D3}");
        public bool Play() => SendCommand("PLAY");
        public bool Stop() => SendCommand("STOP");
        public bool Pause() => SendCommand("PAUSE");
        public bool Resume() => SendCommand("RESUME");
        public bool Next() => SendCommand("NEXT");
        public bool Previous() => SendCommand("PREV");
        public bool SetVolume(int level) => SendCommand($"VOL:{ClampVolume(level, 0, 30)}");
        public bool GetStatus() => SendCommand("STATUS");
        public bool TestSound() => SendCommand("TEST");
        public bool ResetPlayer() => SendCommand("RESET");

        public void Dispose()
        {
            Disconnect();
            GC.SuppressFinalize(this);
        }
    }
}