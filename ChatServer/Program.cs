using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

namespace ChatServer
{
    class Program
    {
        private static readonly Dictionary<string, TcpClient> _clients = new Dictionary<string, TcpClient>();
        private static readonly object _lock = new object();

        static async Task Main(string[] args)
        {
            IPAddress ip = IPAddress.Any;
            int port = 5000;
            var listener = new TcpListener(ip, port);

            try
            {
                listener.Start();
                Console.WriteLine($"Server started on port {port}. Waiting for connections...");

                while (true)
                {
                    TcpClient client = await listener.AcceptTcpClientAsync();
                    _ = Task.Run(() => HandleClientAsync(client));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
            }
            finally
            {
                listener.Stop();
            }
        }

        private static async Task HandleClientAsync(TcpClient client)
        {
            StreamReader? reader = null;
            string? username = null;

            try
            {
                var stream = client.GetStream();
                reader = new StreamReader(stream);
                var writer = new StreamWriter(stream) { AutoFlush = true };

                var firstLine = await reader.ReadLineAsync();
                if (firstLine != null)
                {
                    var joinMessage = JsonSerializer.Deserialize<ChatMessage>(firstLine);
                    if (joinMessage?.Type == "join" && !string.IsNullOrEmpty(joinMessage.From))
                    {
                        username = joinMessage.From;

                        bool isUsernameTaken = false;
                        lock (_lock)
                        {
                            if (_clients.ContainsKey(username))
                            {
                                isUsernameTaken = true;
                            }
                            else
                            {
                                _clients.Add(username, client);
                            }
                        }

                        if (isUsernameTaken)
                        {
                            var errorMessage = new ChatMessage { Type = "sys", Text = $"Error: Username '{username}' is already taken." };
                            await writer.WriteLineAsync(JsonSerializer.Serialize(errorMessage));
                            Console.WriteLine($"[-] Connection rejected for {username}: username taken.");
                            return; 
                        }

                        Console.WriteLine($"[+] {username} has connected.");
                        await BroadcastSystemMessageAsync($"{username} has joined the chat.");
                        await BroadcastUserListAsync();
                    }
                }
                
                while (true)
                {
                    var line = await reader.ReadLineAsync();
                    if (line == null) break;

                    var message = JsonSerializer.Deserialize<ChatMessage>(line);
                    if (message == null) continue;

                    // =================================================================
                    // 🔹 PERUBAHAN: Server sekarang memproses pesan tipe "typing" 🔹
                    if (message.Type == "msg")
                    {
                        if (message.IsPrivate && !string.IsNullOrEmpty(message.To))
                        {
                            await SendPrivateMessageAsync(line, message.From, message.To);
                        }
                        else
                        {
                            await BroadcastToAllAsync(line);
                        }
                    }
                    else if (message.Type == "typing")
                    {
                        // Teruskan notifikasi mengetik ke semua klien KECUALI si pengirim
                        await BroadcastToAllAsync(line, username);
                    }
                    // =================================================================
                }
            }
            catch (IOException)
            {
                // Klien menutup koneksi secara paksa, ini normal.
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Unexpected error with client {username ?? "unknown"}: {ex.Message}");
            }
            finally
            {
                if (username != null)
                {
                    lock (_lock)
                    {
                        if (_clients.ContainsKey(username))
                        {
                            _clients.Remove(username);
                        }
                    }
                    Console.WriteLine($"[-] {username} has disconnected.");
                    await BroadcastSystemMessageAsync($"{username} has left the chat.");
                    await BroadcastUserListAsync();
                }
                client.Close();
            }
        }

        private static async Task SendPrivateMessageAsync(string jsonMessage, string from, string to)
        {
            TcpClient? receiverClient = null;
            TcpClient? senderClient = null;

            lock (_lock)
            {
                _clients.TryGetValue(to, out receiverClient);
                _clients.TryGetValue(from, out senderClient);
            }

            if (receiverClient != null)
            {
                try
                {
                    var writer = new StreamWriter(receiverClient.GetStream()) { AutoFlush = true };
                    await writer.WriteLineAsync(jsonMessage);
                }
                catch { /* Abaikan jika gagal */ }
            }

            if (senderClient != null)
            {
                try
                {
                    var writer = new StreamWriter(senderClient.GetStream()) { AutoFlush = true };
                    await writer.WriteLineAsync(jsonMessage);
                }
                catch { /* Abaikan jika gagal */ }
            }
        }
        
        // =================================================================
        // 🔹 PERUBAHAN: Menambahkan parameter opsional untuk mengecualikan pengirim 🔹
        private static async Task BroadcastToAllAsync(string jsonMessage, string? excludeUsername = null)
        {
            List<TcpClient> targetClients = new List<TcpClient>();
            lock (_lock)
            {
                // Jika ada username yang dikecualikan, filter daftar klien
                foreach (var entry in _clients)
                {
                    if (entry.Key != excludeUsername)
                    {
                        targetClients.Add(entry.Value);
                    }
                }
            }

            foreach (var client in targetClients)
            {
                try
                {
                    var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
                    await writer.WriteLineAsync(jsonMessage);
                }
                catch { /* Abaikan jika gagal mengirim ke satu klien */ }
            }
        }
        // =================================================================

        private static async Task BroadcastSystemMessageAsync(string text)
        {
            var sysMessage = new ChatMessage
            {
                Type = "sys",
                Text = text
            };
            string jsonMessage = JsonSerializer.Serialize(sysMessage);
            await BroadcastToAllAsync(jsonMessage);
        }

        private static async Task BroadcastUserListAsync()
        {
            List<string> userList;
            lock (_lock)
            {
                userList = _clients.Keys.ToList();
            }

            var userListMessage = new ChatMessage
            {
                Type = "user_list",
                UserList = userList
            };
            
            string jsonMessage = JsonSerializer.Serialize(userListMessage);
            Console.WriteLine($"Broadcasting user list: {string.Join(", ", userList)}");
            await BroadcastToAllAsync(jsonMessage);
        }
    }
}