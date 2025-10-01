using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ChatClient
{
    public partial class MainWindow : Window
    {
        private TcpClient? _tcp;
        private StreamReader? _reader;
        private StreamWriter? _writer;
        private CancellationTokenSource? _cts;
        private string? _username;
        private string? _privateRecipient = null;
        
        // Variabel untuk fitur indikator mengetik
        private Timer? _typingTimer;
        private bool _isCurrentlyTyping = false;
        private readonly HashSet<string> _typingUsers = new HashSet<string>();

        public MainWindow()
        {
            InitializeComponent();
            // Hubungkan event TextChanged untuk deteksi ketikan
            InputTextBox.TextChanged += InputTextBox_TextChanged;
        }

        private async void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string ip = IpTextBox.Text;
                int port = int.Parse(PortTextBox.Text);
                _username = UserTextBox.Text;

                if (string.IsNullOrWhiteSpace(_username))
                {
                    MessageBox.Show("Username cannot be empty.");
                    return;
                }

                _tcp = new TcpClient();
                await _tcp.ConnectAsync(ip, port);

                var stream = _tcp.GetStream();
                _reader = new StreamReader(stream);
                _writer = new StreamWriter(stream) { AutoFlush = true };

                var joinMessage = new ChatMessage
                {
                    Type = "join",
                    From = _username,
                    Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                };
                await _writer.WriteLineAsync(JsonSerializer.Serialize(joinMessage));
                
                _cts = new CancellationTokenSource();
                _ = Task.Run(() => ListenForMessages(_cts.Token), _cts.Token);

                MessagesListBox.Items.Add($"Connected as {_username}");
                ConnectButton.IsEnabled = false;
                DisconnectButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Connection error: {ex.Message}");
            }
        }

        private void DisconnectButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _cts?.Cancel();
                _reader?.Close();
                _writer?.Close();
                _tcp?.Close();
            }
            catch { /* Ignore errors on close */ }
            
            MessagesListBox.Items.Add("Disconnected.");
            UserListBox.Items.Clear();
            ConnectButton.IsEnabled = true;
            DisconnectButton.IsEnabled = false;
            
            _privateRecipient = null;
            UpdatePrivateMessageIndicator();
            _typingUsers.Clear();
            UpdateTypingIndicator();
        }

        private async void SendButton_Click(object sender, RoutedEventArgs e)
        {
            if (_writer != null && !string.IsNullOrWhiteSpace(InputTextBox.Text))
            {
                try
                {
                    var message = new ChatMessage
                    {
                        Type = "msg",
                        From = _username,
                        Text = InputTextBox.Text,
                        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                        IsPrivate = !string.IsNullOrEmpty(_privateRecipient),
                        To = _privateRecipient
                    };

                    string jsonMessage = JsonSerializer.Serialize(message);
                    await _writer.WriteLineAsync(jsonMessage);
                    InputTextBox.Clear(); // Ini juga akan memicu TextChanged dan menghentikan status "is typing"
                }
                catch (Exception ex)
                {
                    MessagesListBox.Items.Add($"Error sending message: {ex.Message}");
                }
            }
        }

        private void InputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (Keyboard.Modifiers == ModifierKeys.Shift) { return; }
                SendButton_Click(sender, e);
                e.Handled = true;
            }
        }

        private async Task ListenForMessages(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested && _reader != null)
                {
                    var line = await _reader.ReadLineAsync();
                    if (line == null)
                    {
                        Dispatcher.Invoke(() => MessagesListBox.Items.Add("Server has closed the connection."));
                        break;
                    }

                    var message = JsonSerializer.Deserialize<ChatMessage>(line);
                    if (message == null) continue;

                    Dispatcher.Invoke(() =>
                    {
                        switch (message.Type)
                        {
                            case "msg":
                                string displayText;
                                if (message.IsPrivate)
                                {
                                    if (_username == message.From)
                                        displayText = $"To {message.To} (Privately): {message.Text}";
                                    else
                                        displayText = $"From {message.From} (Privately): {message.Text}";
                                }
                                else
                                {
                                    displayText = $"[{DateTime.Now:HH:mm:ss}] {message.From}: {message.Text}";
                                }
                                MessagesListBox.Items.Add(displayText);
                                ScrollMessagesToEnd();
                                break;
                            case "sys":
                                MessagesListBox.Items.Add($"-- {message.Text} --");
                                ScrollMessagesToEnd();
                                break;
                            case "user_list":
                                object selectedItem = UserListBox.SelectedItem;
                                _typingUsers.Clear(); // Hapus status typing saat daftar user diperbarui
                                UserListBox.Items.Clear();
                                if (message.UserList != null)
                                {
                                    foreach (var user in message.UserList)
                                    {
                                        UserListBox.Items.Add(user);
                                    }
                                }
                                if (selectedItem != null && UserListBox.Items.Contains(selectedItem))
                                {
                                    UserListBox.SelectedItem = selectedItem;
                                }
                                UpdateTypingIndicator(); // Perbarui indikator setelah daftar user berubah
                                break;
                            case "typing":
                                if (message.From != null)
                                {
                                    if (message.IsTyping)
                                        _typingUsers.Add(message.From);
                                    else
                                        _typingUsers.Remove(message.From);
                                    
                                    UpdateTypingIndicator();
                                }
                                break;
                        }
                    });
                }
            }
            catch (IOException)
            {
                Dispatcher.Invoke(() => MessagesListBox.Items.Add("Connection to the server has been lost."));
            }
            catch (Exception) { /* Handle other exceptions if needed */ }
            finally
            {
                Dispatcher.Invoke(() =>
                {
                    if (ConnectButton.IsEnabled == false)
                    {
                        DisconnectButton_Click(this, new RoutedEventArgs());
                    }
                });
            }
        }
        
        private void UserListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (UserListBox.SelectedItem is string selectedUsername && selectedUsername != _username)
            {
                _privateRecipient = selectedUsername;
            }
            else
            {
                _privateRecipient = null;
                if (UserListBox.SelectedItem != null) // Hanya batalkan jika user klik dirinya sendiri
                {
                    UserListBox.SelectedItem = null;
                }
            }
            UpdatePrivateMessageIndicator();
        }

        private void ClearPrivateRecipientButton_Click(object sender, RoutedEventArgs e)
        {
            _privateRecipient = null;
            UserListBox.SelectedItem = null;
            UpdatePrivateMessageIndicator();
        }

        private void UpdatePrivateMessageIndicator()
        {
            if (!string.IsNullOrEmpty(_privateRecipient))
            {
                PrivateMessageRecipientName.Text = _privateRecipient;
                PrivateMessageIndicator.Visibility = Visibility.Visible;
            }
            else
            {
                PrivateMessageIndicator.Visibility = Visibility.Collapsed;
            }
        }
        
        private void InputTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _typingTimer?.Dispose();

            if (string.IsNullOrEmpty(InputTextBox.Text))
            {
                if (_isCurrentlyTyping)
                {
                    SendTypingNotification(false);
                    _isCurrentlyTyping = false;
                }
                return;
            }

            if (!_isCurrentlyTyping)
            {
                SendTypingNotification(true);
                _isCurrentlyTyping = true;
            }
            
            _typingTimer = new Timer(OnTypingTimerElapsed, null, 3000, Timeout.Infinite);
        }

        private void OnTypingTimerElapsed(object? state)
        {
            if (_isCurrentlyTyping)
            {
                SendTypingNotification(false);
                _isCurrentlyTyping = false;
            }
        }

        private async void SendTypingNotification(bool isTyping)
        {
            if (_writer == null || _tcp?.Connected == false) return;
            try
            {
                var typingMessage = new ChatMessage
                {
                    Type = "typing",
                    From = _username,
                    IsTyping = isTyping
                };
                string jsonMessage = JsonSerializer.Serialize(typingMessage);
                await _writer.WriteLineAsync(jsonMessage);
            }
            catch { /* Abaikan error koneksi saat mengirim status typing */ }
        }

        private void UpdateTypingIndicator()
        {
            if (_typingUsers.Count == 0)
            {
                TypingIndicator.Visibility = Visibility.Collapsed;
            }
            else if (_typingUsers.Count == 1)
            {
                TypingIndicator.Text = $"{_typingUsers.First()} is typing...";
                TypingIndicator.Visibility = Visibility.Visible;
            }
            else
            {
                TypingIndicator.Text = "Several people are typing...";
                TypingIndicator.Visibility = Visibility.Visible;
            }
        }
        
        private void ScrollMessagesToEnd()
        {
            if (MessagesListBox.Items.Count > 0)
            {
                var lastItem = MessagesListBox.Items[MessagesListBox.Items.Count - 1];
                MessagesListBox.ScrollIntoView(lastItem);
            }
        }

        #region Theme Methods
        private void ThemeToggle_Checked(object sender, RoutedEventArgs e) { ApplyTheme("Themes/LightTheme.xaml"); }
        private void ThemeToggle_Unchecked(object sender, RoutedEventArgs e) { ApplyTheme("Themes/DarkTheme.xaml"); }
        private void ApplyTheme(string themePath)
        {
            var dict = new ResourceDictionary { Source = new Uri(themePath, UriKind.Relative) };
            Application.Current.Resources.MergedDictionaries.Clear();
            Application.Current.Resources.MergedDictionaries.Add(dict);
        }
        #endregion
    }
}