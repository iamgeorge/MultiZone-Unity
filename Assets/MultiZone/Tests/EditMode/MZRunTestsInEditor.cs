using System.IO;
using System.Reflection;
using System.Text;
using Unity.PolySpatial;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace MultiZone.Tests
{
    /// <summary>
    /// Runs the tests inside the open Editor, so nobody has to close it. Write "EditMode" or "PlayMode" to
    /// Temp/mz-run-tests.txt; within two seconds the run starts (unless Play is on), and the results go to
    /// Temp/mz-test-results.txt and one "[MZ tests]" line in the log. During a PlayMode run, Play to Device is
    /// switched off so the test scenes are not streamed to a headset, and switched back on afterwards.
    /// </summary>
    [InitializeOnLoad]
    static class MZRunTestsInEditor
    {
        const string Request = "Temp/mz-run-tests.txt", Results = "Temp/mz-test-results.txt";
        const string RestoreKey = "MZRunTests.RestorePlayToDevice";
        static double next;

        static MZRunTestsInEditor()
        {
            if (Application.isBatchMode) return;
            // Registered on every load, so the results arrive after the domain reloads of a PlayMode run.
            ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new Callbacks());
            EditorApplication.update += Poll;
            // A PlayMode run that was stopped (or an Editor that was closed during one) never reaches RunFinished.
            // Turn Play to Device back on the next time the Editor loads outside a run.
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorPrefs.GetBool(RestoreKey, false)) return;
                EditorPrefs.DeleteKey(RestoreKey);
                SetPlayToDevice(true);
                Debug.Log("[MZ tests] Play to Device switched back on after an interrupted PlayMode run.");
            };
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 2.0;
            if (!File.Exists(Request) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            // "EditMode" or "PlayMode", optionally followed by ":" and test names (full names, comma separated), which
            // also runs tests marked Explicit.
            string[] request = File.ReadAllText(Request).Trim().Split(new[] { ':' }, 2);
            string mode = request[0].Trim();
            string[] names = request.Length > 1 ? request[1].Split(',') : null;
            File.Delete(Request);
            bool play = mode == "PlayMode";
            if (play && SetPlayToDevice(false)) EditorPrefs.SetBool(RestoreKey, true);
            File.WriteAllText(Results, "running " + mode + "\n");
            Debug.Log("[MZ tests] running " + mode);
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter { testMode = play ? TestMode.PlayMode : TestMode.EditMode, testNames = names }));
        }

        /// <summary>Sets PolySpatial's "Connect to Play to Device". Returns true when it was on and is now off.</summary>
        static bool SetPlayToDevice(bool on)
        {
            var s = PolySpatialUserSettings.Instance;
            if (s == null) return false;
            var p = typeof(PolySpatialUserSettings).GetProperty("ConnectToPlayToDevice", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p == null) return false;
            bool was = (bool)p.GetValue(s);
            if (was == on) return false;
            p.SetValue(s, on);
            return true;
        }

        sealed class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                var sb = new StringBuilder();
                sb.AppendLine("finished " + result.TestStatus + ": passed " + result.PassCount + ", failed " + result.FailCount
                    + ", skipped " + result.SkipCount + ", inconclusive " + result.InconclusiveCount);
                Collect(result, sb);
                File.WriteAllText(Results, sb.ToString());
                Debug.Log("[MZ tests] " + sb.ToString().Split('\n')[0]);
                if (EditorPrefs.GetBool(RestoreKey, false))
                {
                    EditorPrefs.DeleteKey(RestoreKey);
                    SetPlayToDevice(true);
                }
            }

            static void Collect(ITestResultAdaptor r, StringBuilder sb)
            {
                if (r.HasChildren)
                {
                    foreach (var c in r.Children) Collect(c, sb);
                    return;
                }
                if (r.TestStatus == TestStatus.Failed)
                    sb.AppendLine("FAIL " + r.FullName + "\n  " + (r.Message ?? "").Trim() + "\n" + (r.StackTrace ?? "").Trim() + "\n");
            }
        }
    }
}
