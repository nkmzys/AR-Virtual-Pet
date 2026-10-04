using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using Experiment1;
using UnityEditor;
using UnityEngine;

// Uses the current experiment scene; never saves or closes the user's Editor.
[InitializeOnLoad]
public static class ExperimentLogRelayVerifier
{
    private const string Key = "ExperimentLogRelayVerification";
    static ExperimentLogRelayVerifier() { EditorApplication.update += Update; }

    [MenuItem("Tools/Experiment 1/Verify PC Log Relay")]
    public static void Start()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
        if (UnityEngine.Object.FindAnyObjectByType<InterventionController>() == null) throw new InvalidOperationException("Open an experiment scene first.");
        SessionState.SetBool(Key, true);
        SessionState.SetInt(Key + "Phase", 0);
        SessionState.SetString(Key + "Start", EditorApplication.timeSinceStartup.ToString("R", CultureInfo.InvariantCulture));
        EditorApplication.isPlaying = true;
    }

    private static void Update()
    {
        const string request = "Library/ExperimentLogRelay.request";
        if (File.Exists(request) && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(request);
            try { Start(); } catch (Exception exception) { Finish("FAIL: " + exception); }
        }
        if (!SessionState.GetBool(Key, false) || EditorApplication.isCompiling) return;
        try
        {
            double started = double.Parse(SessionState.GetString(Key + "Start", "0"), CultureInfo.InvariantCulture);
            if (EditorApplication.timeSinceStartup - started > 120) throw new Exception("Log integration timed out.");
            if (!EditorApplication.isPlaying) return;
            Application.runInBackground = true;
            var controller = UnityEngine.Object.FindAnyObjectByType<InterventionController>();
            var logger = controller.GetComponent<ExperimentLogger>();
            var relay = controller.GetComponent<ExperimentLogRelay>();
            if (relay == null || !relay.IsListening || !logger.IsLogging) return;
            int phase = SessionState.GetInt(Key + "Phase", 0);
            if (phase == 0)
            {
                // Short Finish only during this test's Play session, never saved to the scene.
                var data = new SerializedObject(controller);
                data.FindProperty("finishDisplaySeconds").floatValue = 0.5f;
                data.ApplyModifiedPropertiesWithoutUndo();
                SessionState.SetString(Key + "Csv", logger.LogFilePath);
                Send(controller.GetComponent<NotificationReceiver>().Port);
                SessionState.SetInt(Key + "Phase", 1);
            }
            else if (phase == 1 && controller.State == InterventionState.Prompt)
            {
                controller.Accept();
                int count = relay.PendingCount;
                if (count < 5) throw new Exception("Offline events were not retained.");
                relay.enabled = false;
                relay.enabled = true;
                if (relay.PendingCount != count) throw new Exception("Relay restart lost pending events.");
                string session = Path.GetFileNameWithoutExtension(logger.LogFilePath).Split('_').Last();
                File.WriteAllText("Library/ExperimentLogRelay-ready.txt", session + "\n" + logger.LogFilePath + "\nRetained after restart: " + relay.PendingCount);
                SessionState.SetInt(Key + "Phase", 2);
            }
            else if (phase == 2 && File.Exists("Library/ExperimentLogRelay.continue"))
            {
                File.Delete("Library/ExperimentLogRelay.continue");
                controller.Complete();
                SessionState.SetInt(Key + "Phase", 3);
            }
            else if (phase == 3 && controller.State == InterventionState.Waiting)
            {
                Send(controller.GetComponent<NotificationReceiver>().Port);
                SessionState.SetInt(Key + "Phase", 4);
            }
            else if (phase == 4 && controller.State == InterventionState.Prompt)
            {
                controller.Decline();
                SessionState.SetInt(Key + "Phase", 5);
            }
            else if (phase == 5 && controller.State == InterventionState.Waiting && relay.PendingCount == 0)
            {
                string[] rows;
                using (var stream = new FileStream(logger.LogFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream)) rows = reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                string[] expected = { "waiting_shown", "notification_received", "prompt_shown", "accepted", "exercise_shown", "exercise_completed", "finish_shown", "waiting_returned", "notification_received", "prompt_shown", "declined", "finish_shown", "waiting_returned" };
                if (!rows.Skip(1).Select(line => line.Substring(line.IndexOf(',') + 1)).SequenceEqual(expected)) throw new Exception("Local CSV event order mismatch.");
                Finish("PASS: real TCP notification events, local CSV unchanged, five offline events survived relay restart, PC acknowledged all thirteen events.");
            }
        }
        catch (Exception exception) { Finish("FAIL: " + exception); }
    }
    private static void Send(int port)
    {
        using (var client = new TcpClient())
        {
            var connect = client.BeginConnect("127.0.0.1", port, null, null);
            if (!connect.AsyncWaitHandle.WaitOne(1000)) throw new Exception("Notification connection timed out.");
            client.EndConnect(connect);
            byte[] bytes = Encoding.ASCII.GetBytes("SHOW_NOTIFICATION\n");
            client.GetStream().Write(bytes, 0, bytes.Length);
        }
    }
    private static void Finish(string result)
    {
        SessionState.SetBool(Key, false);
        File.WriteAllText("Library/ExperimentLogRelay-result.txt", result + "\nCSV: " + SessionState.GetString(Key + "Csv", ""));
        Debug.Log(result);
        EditorApplication.isPlaying = false;
    }
}
