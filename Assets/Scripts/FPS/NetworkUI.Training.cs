using System.Collections;
using System.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;
using static AirsoftFPS.UIKit;

namespace AirsoftFPS
{
    // Main menu TRAINING button: hosts a private session on this computer only (loopback address and
    // a random port, so nobody can join) and goes straight into the firing range (MatchNet.Training.cs,
    // TrainingRange). Leaving from the pause menu ends the session like any match.
    public partial class NetworkUI
    {
        void AddTrainingButton(RectTransform stage)
        {
            var btn = Button(stage, "TRAINING", Btn.Secondary, 16, () => _ = OnTraining(), F.CondBold);
            btn.GetComponent<RectTransform>().At(1f, 1f, -48, -228, 292, 44);
            connectButtons.Add(btn);
        }

        async Task OnTraining()
        {
            if (busy) return;
            busy = true;
            try
            {
                JoinCode = "";
                SetConnectButtons(false);
                await ResetNetcodeAsync();
                CaptureName();
                Transport.SetConnectionData("127.0.0.1", (ushort)Random.Range(20000, 40000), "127.0.0.1");
                if (!NetworkManager.Singleton.StartHost())
                {
                    MenuHint("Couldn’t start the training. Try again.");
                    return;
                }
                MenuHint("Loading the firing range…", false);
                StartCoroutine(StartTrainingWhenReady());
            }
            finally { busy = false; SetConnectButtons(true); }
        }

        // The host's own roster entry appears a frame or two after StartHost.
        IEnumerator StartTrainingWhenReady()
        {
            float until = Time.unscaledTime + 6f;
            while (Time.unscaledTime < until)
            {
                var mn = MatchNet.Instance;
                if (mn != null && mn.IsHost && mn.Roster.Count > 0) { mn.HostStartTraining(); yield break; }
                yield return null;
            }
            MenuHint("The training didn’t start. Try again.");
            if (NetworkManager.Singleton != null) NetworkManager.Singleton.Shutdown();
        }
    }
}
