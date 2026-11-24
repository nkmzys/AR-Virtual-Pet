using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Experiment1
{
    // Outbound events over a PC-initiated TCP connection. No UI/AR/dog dependencies.
    public sealed class ExperimentLogRelay : MonoBehaviour
    {
        [Serializable]
        private sealed class Record
        {
            public int version = 1;
            public string event_id, session_id, device_id, condition, timestamp;
            public string @event;
            public long sequence;
        }
        private sealed class Pending
        {
            public string Path, Json, EventId;
        }
        [SerializeField, Range(1024, 65535)] private int port = 5056;
        public int Port => port;
        public bool IsListening => running;
        public bool IsConnected => connected;
        public int PendingCount { get { lock (gate) return pending.Count; } }
        private readonly object gate = new object();
        private readonly Queue<Pending> pending = new Queue<Pending>();
        private readonly ConcurrentQueue<string> errors = new ConcurrentQueue<string>();
        private string outbox, deviceId, condition;
        private long order;
        private TcpListener listener;
        private TcpClient activeClient;
        private Thread worker;
        private volatile bool running, connected;

        private void OnEnable()
        {
            try
            {
                string directory = Path.Combine(Application.persistentDataPath, "Experiment1", "RemoteLogs");
                outbox = Path.Combine(directory, "Outbox");
                Directory.CreateDirectory(outbox);
                string identity = Path.Combine(directory, "device-id.txt");
                deviceId = File.Exists(identity) ? File.ReadAllText(identity).Trim() : Guid.NewGuid().ToString("N");
                if (!Guid.TryParseExact(deviceId, "N", out _)) deviceId = Guid.NewGuid().ToString("N");
                File.WriteAllText(identity, deviceId, new UTF8Encoding(false));
                condition = gameObject.scene.name;
                lock (gate)
                {
                    pending.Clear(); order = 0;
                    string[] files = Directory.GetFiles(outbox, "*.json");
                    Array.Sort(files, StringComparer.Ordinal);
                    foreach (string file in files)
                    {
                        string json = File.ReadAllText(file, Encoding.UTF8);
                        var record = JsonUtility.FromJson<Record>(json);
                        if (record == null || !Guid.TryParseExact(record.event_id, "N", out _))
                        { Debug.LogError("[ExperimentLogRelay] Invalid retained event: " + file, this); continue; }
                        pending.Enqueue(new Pending { Path = file, Json = json, EventId = record.event_id });
                        if (long.TryParse(Path.GetFileName(file).Substring(0, 20), out long savedOrder)) order = Math.Max(order, savedOrder);
                    }
                }
                listener = new TcpListener(IPAddress.Any, port);
                listener.Start(4);
                running = true;
                worker = new Thread(Listen) { IsBackground = true, Name = "Experiment1 log relay" };
                worker.Start();
                Debug.Log("[ExperimentLogRelay] PC logs on TCP port " + port + "; retained events: " + PendingCount, this);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is SocketException || exception is ArgumentException)
            {
                running = false;
                listener?.Stop();
                Debug.LogError("[ExperimentLogRelay] Cannot start relay: " + exception.Message, this);
            }
        }

        public void RecordEvent(string name, DateTimeOffset timestamp, string sessionId, long sequence)
        {
            if (outbox == null || deviceId == null) return;
            try
            {
                var record = new Record
                {
                    event_id = Guid.NewGuid().ToString("N"), session_id = sessionId,
                    device_id = deviceId, condition = condition,
                    timestamp = timestamp.ToString("O", CultureInfo.InvariantCulture), @event = name,
                    sequence = sequence
                };
                string json = JsonUtility.ToJson(record);
                lock (gate)
                {
                    string file = Path.Combine(outbox, (++order).ToString("D20", CultureInfo.InvariantCulture) + "_" + record.event_id + ".json");
                    // Publish only after durable write; incomplete .tmp files are never transmitted.
                    string temporary = file + ".tmp";
                    byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                    File.Move(temporary, file);
                    pending.Enqueue(new Pending { Path = file, Json = json, EventId = record.event_id });
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            { Debug.LogError("[ExperimentLogRelay] Cannot retain event: " + exception.Message, this); }
        }

        private void Listen()
        {
            while (running)
            {
                try
                {
                    using (var client = listener.AcceptTcpClient())
                    {
                        lock (gate) { if (!running) return; activeClient = client; }
                        client.NoDelay = true;
                        client.SendTimeout = client.ReceiveTimeout = 5000;
                        connected = true;
                        using (var stream = client.GetStream())
                        {
                            while (running)
                            {
                                Pending item;
                                lock (gate) item = pending.Count == 0 ? null : pending.Peek();
                                if (item == null)
                                {
                                    Send(stream, "PING");
                                    if (ReadLine(stream) != "PONG") break;
                                    for (int i = 0; running && i < 10 && PendingCount == 0; i++) Thread.Sleep(100);
                                    continue;
                                }
                                Send(stream, item.Json);
                                if (ReadLine(stream) != "ACK " + item.EventId) break;
                                lock (gate)
                                {
                                    File.Delete(item.Path);
                                    pending.Dequeue();
                                }
                            }
                        }
                    }
                }
                catch (IOException) { /* Unacknowledged events stay on disk and are resent. */ }
                catch (SocketException) { /* Includes disconnect; listener accepts reconnection. */ }
                catch (UnauthorizedAccessException exception) { errors.Enqueue(exception.Message); }
                catch (ObjectDisposedException) { if (!running) return; }
                finally { connected = false; lock (gate) activeClient = null; }
            }
        }

        private static void Send(NetworkStream stream, string line)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            stream.Write(bytes, 0, bytes.Length);
        }
        private static string ReadLine(NetworkStream stream)
        {
            var line = new StringBuilder();
            while (line.Length <= 128)
            {
                int value = stream.ReadByte();
                if (value < 0) throw new IOException("PC disconnected before acknowledgement.");
                if (value == '\n') return line.ToString().TrimEnd('\r');
                line.Append((char)value);
            }
            throw new IOException("PC acknowledgement too long.");
        }
        private void Update()
        {
            while (errors.TryDequeue(out string error)) Debug.LogError("[ExperimentLogRelay] " + error, this);
        }
        private void OnDisable()
        {
            running = false;
            listener?.Stop();
            lock (gate) { activeClient?.Close(); }
            if (worker != null && worker.IsAlive && !worker.Join(1500)) Debug.LogWarning("[ExperimentLogRelay] Worker is stopping.", this);
            // Keep files for the next Play/app launch; never delete on shutdown.
        }
    }
}
