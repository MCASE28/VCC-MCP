using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VccMcp.World
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class WorldAction : UdonSharpBehaviour
    {
        public string action = "toggle";
        public GameObject target;
        public bool useTrigger;
        public bool restoreOnExit;
        public VRCStation seat;

        private void Start()
        {
            DisableInteractive = useTrigger;
        }

        public override void Interact()
        {
            if (!useTrigger) Activate();
        }

        public override void OnPlayerTriggerEnter(VRCPlayerApi player)
        {
            if (useTrigger && Utilities.IsValid(player) && player.isLocal) Activate();
        }

        public override void OnPlayerTriggerExit(VRCPlayerApi player)
        {
            if (useTrigger && restoreOnExit && Utilities.IsValid(player) && player.isLocal && Utilities.IsValid(target))
                target.SetActive(action == "hide");
        }

        private void Activate()
        {
            VRCPlayerApi player = Networking.LocalPlayer;
            if (action == "seat")
            {
                if (Utilities.IsValid(player) && Utilities.IsValid(seat)) seat.UseStation(player);
                return;
            }
            if (!Utilities.IsValid(target)) return;
            if (action == "toggle") target.SetActive(!target.activeSelf);
            else if (action == "show") target.SetActive(true);
            else if (action == "hide") target.SetActive(false);
            else if (action == "teleport" && Utilities.IsValid(player))
                player.TeleportTo(target.transform.position, target.transform.rotation);
            else if (action == "audio")
            {
                AudioSource source = target.GetComponent<AudioSource>();
                if (!Utilities.IsValid(source)) return;
                if (source.isPlaying) source.Stop();
                else source.Play();
            }
        }
    }
}
