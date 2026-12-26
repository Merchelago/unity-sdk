using System;
using UnityEditor;
using UnityEngine;

namespace VhrGames.Sdk.Editor
{
    public static class VhrPlayerToolsChecks
    {
        [MenuItem("VHR Games/Проверки/Демо и управление")]
        private static void Menu()
        {
            Verify();
            Debug.Log("VHR · правила демо, переназначение и безопасная область проверены.");
        }

        public static void Verify()
        {
            VhrAccessState Read(string access, VhrAccessOrigin origin = VhrAccessOrigin.Server, bool enabled = true) =>
                VhrAccessCodec.FromParts("premium", access, "demo", 100, true, true, origin, enabled);
            var demo = Read("demo");
            Check(demo.DemoInterstitials && VhrAdsService.IsAllowed(demo,VhrAdKind.Interstitial), "demo");
            Check(!VhrAdsService.IsAllowed(demo,VhrAdKind.Rewarded), "no demo reward");
            Check(!Read("full").DemoInterstitials && !Read("none").DemoInterstitials, "no full/none");
            Check(!Read("demo", VhrAccessOrigin.Token).DemoInterstitials, "no token-only permission");
            Check(!Read("demo", enabled:false).DemoInterstitials, "opt out");
            Check(Read("demo", VhrAccessOrigin.Host).DemoInterstitials, "host");
            Check(!demo.SameAs(Read("demo", enabled:false)), "access changes when studio toggles ads");
            Check(VhrAccessCodec.FromJson("{\"gameType\":\"premium\",\"access\":\"demo\",\"source\":\"demo\",\"hasDemo\":true,\"demoInterstitials\":true}",
                VhrAccessOrigin.Server)?.DemoInterstitials == true, "server DTO");
            Check(VhrAdsService.IsAllowed(VhrAccessState.Regular(), VhrAdKind.Rewarded), "free game");
            Check(VhrInput.BrowserCode(KeyCode.LeftArrow) == "ArrowLeft", "arrow code");
            Check(VhrInput.BrowserCode(KeyCode.W) == "KeyW", "physical key");
            Check(!VhrInput.CanBind(KeyCode.Mouse0), "invalid key");
            var bindings = new[] { 1, 2, 3 };
            VhrInput.Swap(bindings, 1, 3);
            Check(bindings[0] == 1 && bindings[1] == 3 && bindings[2] == 2, "swap");
            var portrait = VhrSafeArea.Normalized(new Rect(0,40,400,720),400,800);
            Check(portrait.x == 0 && Math.Abs(portrait.y - .05f) < .001f && Math.Abs(portrait.height - .9f) < .001f, "portrait");
            var landscape = VhrSafeArea.Normalized(new Rect(40,0,720,400),800,400);
            Check(landscape.y == 0 && Math.Abs(landscape.x - .05f) < .001f && Math.Abs(landscape.width - .9f) < .001f, "landscape");
            Check(VhrSafeArea.Normalized(default,0,0).width == 1, "resize");
        }

        private static void Check(bool success, string stage)
        {
            if (!success) throw new InvalidOperationException("VHR · " + stage);
        }
    }
}
