// =============================================================================
// BroomAnimationBuilder.cs
// Iron Legacy: Industrial Rise — Editor Tool
// =============================================================================
//
// PURPOSE:
//   Menu Item: "Iron Legacy / Generate Broom Setup"
//
//   Programmatically creates:
//     1. Assets/Animations/BroomSweep.anim    — AnimationClip (0.5s sweep)
//     2. Assets/Animations/BroomController.controller — AnimatorController
//        with Idle ↔ Sweep states driven by a "Sweep" trigger parameter.
//
//   Then locates the first prefab named "Broom_Greybox" in the project,
//   adds (or configures) an Animator component on it, assigns the controller,
//   FORCE-SETS HoldableSettings offsets, and saves the prefab.
//
// F12 CONSTRAINT:
//   All animation is driven by the Animator state machine — zero per-frame
//   C# transform writes. The AnimationClip animates localEulerAngles.z so the
//   broom head swings 35° left then returns, simulating a sweeping motion.
//
// =============================================================================

using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace IronLegacy.Editor
{
    public static class BroomAnimationBuilder
    {
        private const string AnimDir            = "Assets/Animations";
        private const string ClipPath           = AnimDir + "/BroomSweep.anim";
        private const string ControllerPath     = AnimDir + "/BroomController.controller";
        private const string PrefabSearchFilter = "t:Prefab Broom_Greybox";

        // Sweep clip parameters — tweak here for feel.
        private const float ClipDuration    = 0.5f;   // seconds for one full swing
        private const float SwingAmplitude  = 35f;    // degrees on Z axis at peak
        private const string SweepTrigger   = "Sweep";
        private const string IdleStateName  = "Idle";
        private const string SweepStateName = "Sweep";

        // HoldableSettings forced values (matches the "correct broom grip" spec).
        private static readonly Vector3 ForcedPosition = new Vector3(0.4f, -0.5f, 0.7f);
        private static readonly Vector3 ForcedRotation = new Vector3(70f, -15f, 0f);

        // ── Menu Entry ────────────────────────────────────────────────────────

        [MenuItem("Iron Legacy/Generate Broom Setup")]
        public static void GenerateBroomSetup()
        {
            // Ensure output directory exists.
            if (!AssetDatabase.IsValidFolder(AnimDir))
            {
                AssetDatabase.CreateFolder("Assets", "Animations");
                Debug.Log("[BroomAnimationBuilder] Created folder: " + AnimDir);
            }

            AnimationClip     clip       = BuildSweepClip();
            AnimatorController controller = BuildAnimatorController(clip);

            ApplyToPrefab(controller);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[BroomAnimationBuilder] ✓ Broom setup complete. " +
                      "Clip: " + ClipPath + "  Controller: " + ControllerPath);
        }

        // ── Step 1 — AnimationClip ─────────────────────────────────────────────

        /// <summary>
        /// Builds a 0.5-second AnimationClip that swings localEulerAngles.z by
        /// <see cref="SwingAmplitude"/> degrees and returns to zero.
        /// Uses three keyframes: 0° → −35° (peak swing) → 0° (return).
        /// The clip is marked as non-looping so the Animator returns to Idle after one play.
        /// </summary>
        private static AnimationClip BuildSweepClip()
        {
            // Load existing clip if one already lives at that path to avoid GUID churn.
            AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
            if (existing != null)
            {
                Debug.Log("[BroomAnimationBuilder] Re-using existing clip at " + ClipPath);
                return existing;
            }

            var clip = new AnimationClip
            {
                name      = "BroomSweep",
                frameRate = 60f,
                wrapMode  = WrapMode.Once
            };

            // Enforce non-looping in the clip's settings (AnimatorController state
            // also controls looping, but belt-and-braces is safer).
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            // ── Keyframes for localEulerAngles.z ──────────────────────────────
            // Frame 0   : 0°      (neutral)
            // Frame 0.25: -35°    (peak swing — negative = sweeps left in local space)
            // Frame 0.5 : 0°      (return to neutral)
            var keys = new[]
            {
                new Keyframe(0f,              0f,             0f,  -2f * SwingAmplitude / ClipDuration),
                new Keyframe(ClipDuration / 2f, -SwingAmplitude, 0f,  0f),
                new Keyframe(ClipDuration,    0f,              2f * SwingAmplitude / ClipDuration, 0f)
            };

            var curve = new AnimationCurve(keys);
            // Smooth the tangents for a natural arc rather than a linear snap.
            for (int i = 0; i < keys.Length; i++)
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Auto);

            clip.SetCurve(string.Empty, typeof(Transform), "localEulerAngles.z", curve);

            AssetDatabase.CreateAsset(clip, ClipPath);
            Debug.Log("[BroomAnimationBuilder] Created clip: " + ClipPath);
            return clip;
        }

        // ── Step 2 — AnimatorController ───────────────────────────────────────

        /// <summary>
        /// Creates (or re-uses) a <see cref="AnimatorController"/> with:
        ///   • "Idle" default state (empty clip or Entry)
        ///   • "Sweep" state using the supplied clip
        ///   • A Trigger parameter named "Sweep"
        ///   • Idle → Sweep transition (has exit time = false, uses trigger)
        ///   • Sweep → Idle transition (has exit time = true, fires when clip finishes)
        /// </summary>
        private static AnimatorController BuildAnimatorController(AnimationClip sweepClip)
        {
            // Re-use existing controller to preserve any manual customisation.
            AnimatorController existing =
                AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (existing != null)
            {
                Debug.Log("[BroomAnimationBuilder] Re-using existing controller at " + ControllerPath);
                return existing;
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            // ── Trigger parameter ──────────────────────────────────────────────
            controller.AddParameter(SweepTrigger, AnimatorControllerParameterType.Trigger);

            // ── States ────────────────────────────────────────────────────────
            AnimatorStateMachine rootSM = controller.layers[0].stateMachine;

            // Idle state — no clip needed; the broom just sits still.
            AnimatorState idleState = rootSM.AddState(IdleStateName);
            rootSM.defaultState = idleState;

            // Sweep state — plays BroomSweep.anim once then returns.
            AnimatorState sweepState = rootSM.AddState(SweepStateName);
            sweepState.motion = sweepClip;

            // ── Transitions ───────────────────────────────────────────────────

            // Idle → Sweep : triggered by "Sweep" trigger, no exit time required.
            AnimatorStateTransition idleToSweep = idleState.AddTransition(sweepState);
            idleToSweep.hasExitTime  = false;
            idleToSweep.duration     = 0.05f;  // 50 ms blend for snappy feel
            idleToSweep.AddCondition(AnimatorConditionMode.If, 0f, SweepTrigger);

            // Sweep → Idle : fires automatically when the clip reaches its end.
            AnimatorStateTransition sweepToIdle = sweepState.AddTransition(idleState);
            sweepToIdle.hasExitTime = true;
            sweepToIdle.exitTime    = 1f;   // 100% of clip duration
            sweepToIdle.duration    = 0.1f; // 100 ms fade back to idle

            Debug.Log("[BroomAnimationBuilder] Created controller: " + ControllerPath);
            return controller;
        }

        // ── Step 3 — Prefab Patching ──────────────────────────────────────────

        /// <summary>
        /// Locates the first "Broom_Greybox" prefab in the project, opens it via
        /// <see cref="PrefabUtility.SaveAsPrefabAsset"/>, adds/configures the
        /// Animator, force-sets <see cref="HoldableSettings"/> offsets, and saves.
        /// </summary>
        private static void ApplyToPrefab(AnimatorController controller)
        {
            // ── Find prefab ───────────────────────────────────────────────────
            string[] guids = AssetDatabase.FindAssets(PrefabSearchFilter);
            if (guids.Length == 0)
            {
                Debug.LogWarning("[BroomAnimationBuilder] No prefab matching '" +
                                 PrefabSearchFilter + "' found. " +
                                 "Skipping prefab patch — add the Animator and " +
                                 "HoldableSettings manually using the Inspector.");
                return;
            }

            string prefabPath = AssetDatabase.GUIDToAssetPath(guids[0]);
            Debug.Log("[BroomAnimationBuilder] Patching prefab: " + prefabPath);

            // Load the prefab asset and work on a temporary instance via EditPrefab.
            using (var editScope = new PrefabEditScope(prefabPath))
            {
                GameObject root = editScope.Root;

                // ── Animator ──────────────────────────────────────────────────
                Animator animator = root.GetComponent<Animator>();
                if (animator == null)
                    animator = root.AddComponent<Animator>();

                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion           = false; // root motion would fight the hold offset

                // ── HoldableSettings FORCE SET ─────────────────────────────────
                // This is the CRITICAL FIX: always overwrite in case the Inspector
                // values drifted or the component was added to the wrong child.
                HoldableSettings hs = root.GetComponent<HoldableSettings>();
                if (hs == null)
                    hs = root.AddComponent<HoldableSettings>();

                hs.localPositionOffset = ForcedPosition;
                hs.localRotationOffset = ForcedRotation;

                EditorUtility.SetDirty(root);
                // editScope.Dispose() saves the prefab automatically.
            }

            Debug.Log("[BroomAnimationBuilder] ✓ Prefab patched: " + prefabPath);
        }

        // ── Utility: PrefabEditScope ──────────────────────────────────────────

        /// <summary>
        /// RAII wrapper around <see cref="PrefabUtility.LoadPrefabContents"/> /
        /// <see cref="PrefabUtility.SaveAsPrefabAsset"/> so the temporary scene
        /// object is always cleaned up, even if an exception is thrown.
        /// </summary>
        private sealed class PrefabEditScope : System.IDisposable
        {
            private readonly string     _assetPath;
            private readonly GameObject _contentsRoot;
            private          bool       _disposed;

            public GameObject Root => _contentsRoot;

            public PrefabEditScope(string assetPath)
            {
                _assetPath    = assetPath;
                _contentsRoot = PrefabUtility.LoadPrefabContents(assetPath);
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                // Save the modified prefab back to disk.
                PrefabUtility.SaveAsPrefabAsset(_contentsRoot, _assetPath);
                // Unload the temporary prefab scene object.
                PrefabUtility.UnloadPrefabContents(_contentsRoot);
            }
        }
    }
}
