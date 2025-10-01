using System.Collections.Generic;

namespace ChatClient
{
    /// <summary>
    /// Merepresentasikan struktur data untuk semua komunikasi antara klien dan server.
    /// Kelas ini diubah (serialisasi) menjadi format JSON saat dikirim melalui jaringan.
    /// </summary>
    public class ChatMessage
    {
        /// <summary>
        /// Menentukan jenis pesan (misalnya, "msg", "sys", "user_list", "join", "typing").
        /// </summary>
        public string Type { get; set; } = "msg";

        /// <summary>
        /// Nama pengguna pengirim pesan.
        /// </summary>
        public string? From { get; set; }

        /// <summary>
        /// Nama pengguna penerima pesan (hanya untuk pesan pribadi).
        /// </summary>
        public string? To { get; set; }

        /// <summary>
        /// Isi teks dari pesan.
        /// </summary>
        public string? Text { get; set; }

        /// <summary>
        /// Penanda apakah pesan ini bersifat pribadi atau publik.
        /// </summary>
        public bool IsPrivate { get; set; } = false;
        
        // =================================================================
        // 🔹 PENAMBAHAN: Untuk mengirim status mengetik (true=mulai, false=berhenti) 🔹
        public bool IsTyping { get; set; }
        // =================================================================

        /// <summary>
        /// Waktu pesan dikirim, dalam format Unix timestamp.
        /// </summary>
        public long Timestamp { get; set; }

        /// <summary>
        /// Daftar semua pengguna yang sedang online (hanya untuk pesan tipe "user_list").
        /// </summary>
        public List<string>? UserList { get; set; }
    }
}