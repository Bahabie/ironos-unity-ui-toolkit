// =============================================================================
// IronLegacySceneSetup.cs
// Iron Legacy: Industrial Rise
// Phase 3.4 — Greybox Test Scene Generator
// =============================================================================
//
// PURPOSE:
//   Editor MenuItem that generates a complete Phase-3 greybox test environment
//   in the active scene with a single menu click. Eliminates manual drag-and-drop
//   setup for QA iterations and scene resets.
//
// USAGE:
//   Unity menu bar ▶ Iron Legacy ▶ Setup Greybox Scene
//
// WHAT IT CREATES:
//   [MANAGERS]          WorkshopManager  (TargetCleanliness = 100)
//                       OrderManager
//                       TerminalManager
//
//   Terminal_Greybox    BoxCollider
//                       TerminalInteractable
//
//   Broom_Greybox       CapsuleCollider
//                       Rigidbody
//                       CleaningTool    (_debrisLayer = Layer 10, via SerializedProperty)
//
//   Debris_Spawns (parent)
//     └─ Debris_0..9   SphereCollider  (Layer 10)
//                       Debris          (_cleanValue = 10)
//
// LAYER CONVENTION:
//   Layer 10 is used for the Debris physics layer. If it has not been named
//   in Project Settings, the script will log a reminder to name it "Debris".
//   The layer index constant is exposed as k_DebrisLayer for easy editing.
//
// SERIALIZEDPROPERTY NOTE:
//   LayerMask and int fields on MonoBehaviours are edited via SerializedObject /
//   SerializedProperty to ensure Undo registration and correct asset dirtying,
//   matching Unity Editor best practices.
//
// =============================================================================

using UnityEngine;
using UnityEditor;
using IronLegacy.Environment;
using IronLegacy.Logistics;

namespace IronLegacy.Editor
{
    /// <summary>
    /// Provides a single-click MenuItem to populate the active scene with all
    /// Phase-3 gameplay objects in their correct greybox configuration.
    /// </summary>
    public static class IronLegacySceneSetup
    {
        // ── Constants ─────────────────────────────────────────────────────────

        /// <summary>
        /// Physics layer index reserved for Debris objects.
        /// Must match the layer configured in Edit ▶ Project Settings ▶ Tags and Layers.
        /// </summary>
        private const int k_DebrisLayer = 10;

        /// <summary>Cleanliness score required to unlock terminal access.</summary>
        private const int k_TargetCleanliness = 100;

        /// <summary>Cleanliness points each Debris piece contributes on clean.</summary>
        private const int k_DebrisCleanValue = 10;

        /// <summary>Number of Debris spheres to spawn.</summary>
        private const int k_DebrisCount = 10;

        /// <summary>Radius of the grid area where Debris spheres are scattered.</summary>
        private const float k_DebrisSpreadRadius = 5f;

        // ── Menu Item ─────────────────────────────────────────────────────────

        [MenuItem("Iron Legacy/Setup Greybox Scene")]
        private static void SetupGreyboxScene()
        {
            // Warn if the active scene is untitled — setup still proceeds.
            if (string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager
                                        .GetActiveScene().path))
            {
                Debug.LogWarning(
                    "[IronLegacy Setup] Active scene is unsaved. " +
                    "Save the scene first to preserve undo history across restarts.");
            }

            // Register a single Undo group so the entire setup can be undone
            // with one Ctrl+Z.
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Iron Legacy Greybox Setup");
            int undoGroup = Undo.GetCurrentGroup();

            WarnIfLayerUnnamed(k_DebrisLayer, "Debris");

            CreateManagers();
            CreateTerminal();
            CreateBroom();
            CreateDebrisParent();
            CreateDeliverySpawnPoint();

            // Collapse all created objects into the registered undo group.
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log(
                "[IronLegacy Setup] Greybox scene populated successfully. " +
                $"Layer {k_DebrisLayer} → Debris. " +
                $"TargetCleanliness = {k_TargetCleanliness}. " +
                $"{k_DebrisCount} debris pieces × {k_DebrisCleanValue}pt each.");
        }

        // ── Section Builders ──────────────────────────────────────────────────

        /// <summary>
        /// Creates the [MANAGERS] GameObject and attaches WorkshopManager,
        /// OrderManager, and TerminalManager.
        /// </summary>
        private static void CreateManagers()
        {
            GameObject managers = CreateGameObject("[MANAGERS]", Vector3.zero, null);

            // WorkshopManager — configure TargetCleanliness via SerializedProperty.
            WorkshopManager wm = Undo.AddComponent<WorkshopManager>(managers);
            SetSerializedInt(wm, "_targetCleanliness", k_TargetCleanliness);
            SetSerializedInt(wm, "_startingCleanliness", 0);

            // OrderManager — no custom fields needed at setup time.
            Undo.AddComponent<OrderManager>(managers);

            // TerminalManager — Inspector refs (PlayerInput, StarterAssetsInputs,
            // TerminalUIRoot) must be wired manually after setup as they require
            // prefab references not available at script generation time.
            Undo.AddComponent<TerminalManager>(managers);

            // DeliveryManager — stages and spawns physical raw materials (Phase 3.6e)
            Undo.AddComponent<DeliveryManager>(managers);

            Debug.Log(
                "[IronLegacy Setup] [MANAGERS] created. " +
                "Wire TerminalManager's PlayerInput, StarterAssetsInputs, and " +
                "TerminalUIRoot references manually in the Inspector.");
        }

        /// <summary>
        /// Creates a grey cube representing the PC terminal with a BoxCollider
        /// and TerminalInteractable. Positioned in front of the player spawn.
        /// </summary>
        private static void CreateTerminal()
        {
            GameObject terminal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            terminal.name = "Terminal_Greybox";
            terminal.transform.position = new Vector3(0f, 0.5f, 3f);
            Undo.RegisterCreatedObjectUndo(terminal, "Create Terminal_Greybox");

            // BoxCollider is already added by CreatePrimitive — no duplicate needed.
            Undo.AddComponent<TerminalInteractable>(terminal);

            Debug.Log("[IronLegacy Setup] Terminal_Greybox created at (0, 0.5, 3).");
        }

        /// <summary>
        /// Creates a cylinder representing the cleaning tool (broom) with a
        /// CapsuleCollider, Rigidbody, and CleaningTool. Assigns the Debris
        /// LayerMask via SerializedProperty.
        /// </summary>
        private static void CreateBroom()
        {
            GameObject broom = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            broom.name = "Broom_Greybox";
            broom.transform.position = new Vector3(-2f, 0.5f, 0f);
            broom.transform.localScale = new Vector3(0.15f, 0.75f, 0.15f);
            Undo.RegisterCreatedObjectUndo(broom, "Create Broom_Greybox");

            // CreatePrimitive adds a CapsuleCollider on Cylinder — already present.
            // Add Rigidbody so PlayerInteractor can manipulate it via physics.
            Rigidbody rb = Undo.AddComponent<Rigidbody>(broom);
            rb.mass = 0.5f;

            // Add CleaningTool and set its LayerMask to include the Debris layer.
            CleaningTool tool = Undo.AddComponent<CleaningTool>(broom);
            SetSerializedLayerMask(tool, "_debrisLayer", k_DebrisLayer);

            Debug.Log("[IronLegacy Setup] Broom_Greybox created at (-2, 0.5, 0). " +
                      $"_debrisLayer set to layer {k_DebrisLayer}.");
        }

        /// <summary>
        /// Creates a designated DeliverySpawnPoint in the workshop where raw material
        /// deliveries are dropped.
        /// </summary>
        private static void CreateDeliverySpawnPoint()
        {
            GameObject spawnPoint = CreateGameObject("DeliverySpawnPoint", new Vector3(1.5f, 0.05f, 2.5f), null);
            Undo.RegisterCreatedObjectUndo(spawnPoint, "Create DeliverySpawnPoint");
        }

        /// <summary>
        /// Creates a parent "Debris_Spawns" GameObject and populates it with
        /// <see cref="k_DebrisCount"/> sphere debris pieces. Each sphere is placed
        /// on <see cref="k_DebrisLayer"/> and has a <see cref="Debris"/> component
        /// with <see cref="k_DebrisCleanValue"/> points.
        /// </summary>
        private static void CreateDebrisParent()
        {
            GameObject parent = CreateGameObject("Debris_Spawns", Vector3.zero, null);

            // Use a deterministic seed so re-running setup produces the same
            // scatter pattern for consistent test conditions.
            Random.InitState(42);

            for (int i = 0; i < k_DebrisCount; i++)
            {
                // Scatter debris in a flat disc at ground level.
                Vector2 disc   = Random.insideUnitCircle * k_DebrisSpreadRadius;
                Vector3 pos    = new Vector3(disc.x, 0.15f, disc.y);

                GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = $"Debris_{i}";
                sphere.transform.position = pos;
                sphere.transform.localScale = Vector3.one * 0.3f;
                sphere.transform.SetParent(parent.transform, worldPositionStays: true);
                Undo.RegisterCreatedObjectUndo(sphere, $"Create Debris_{i}");

                // Assign to the Debris physics layer via SerializedObject so the
                // change is registered with the Undo system and marks the scene dirty.
                SetSerializedLayer(sphere, k_DebrisLayer);

                // SphereCollider is already added by CreatePrimitive.
                // Add Debris component and configure CleanValue.
                Debris debrisComp = Undo.AddComponent<Debris>(sphere);
                SetSerializedInt(debrisComp, "_cleanValue", k_DebrisCleanValue);
            }

            Debug.Log(
                $"[IronLegacy Setup] Debris_Spawns created with {k_DebrisCount} pieces " +
                $"× {k_DebrisCleanValue}pt = {k_DebrisCount * k_DebrisCleanValue}pt total " +
                $"(TargetCleanliness = {k_TargetCleanliness}).");
        }

        // ── Utility: GameObject Factory ───────────────────────────────────────

        /// <summary>
        /// Creates and registers an empty GameObject with the Undo system.
        /// </summary>
        private static GameObject CreateGameObject(
            string name, Vector3 position, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.position = position;

            if (parent != null)
            {
                go.transform.SetParent(parent, worldPositionStays: true);
            }

            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            return go;
        }

        // ── Utility: SerializedProperty Setters ───────────────────────────────

        /// <summary>
        /// Sets an <c>int</c> serialized field on a <see cref="Component"/> by
        /// name, using <see cref="SerializedObject"/> so the change is tracked by
        /// the Undo system and the scene is properly dirtied.
        /// </summary>
        private static void SetSerializedInt(Component target, string fieldName, int value)
        {
            SerializedObject   so   = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);

            if (prop == null)
            {
                Debug.LogWarning(
                    $"[IronLegacy Setup] SerializedProperty '{fieldName}' not found on " +
                    $"{target.GetType().Name}. Skipping.");
                return;
            }

            prop.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Sets a <see cref="LayerMask"/> serialized field on a
        /// <see cref="Component"/> by name. LayerMask is serialized as an int
        /// bitmask — this method constructs the correct bitmask for a single layer.
        /// </summary>
        private static void SetSerializedLayerMask(
            Component target, string fieldName, int layerIndex)
        {
            SerializedObject   so   = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);

            if (prop == null)
            {
                Debug.LogWarning(
                    $"[IronLegacy Setup] SerializedProperty '{fieldName}' not found on " +
                    $"{target.GetType().Name}. Skipping.");
                return;
            }

            // LayerMask is stored as an int bitmask in serialization.
            // 1 << layerIndex sets exactly the bit for this layer.
            prop.intValue = 1 << layerIndex;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Sets the physics layer of a <see cref="GameObject"/> via
        /// <see cref="SerializedObject"/> so the change integrates with Undo.
        /// </summary>
        private static void SetSerializedLayer(GameObject go, int layerIndex)
        {
            SerializedObject   so   = new SerializedObject(go);
            SerializedProperty prop = so.FindProperty("m_Layer");

            if (prop == null)
            {
                // Fallback: direct assignment if serialized path is unavailable.
                go.layer = layerIndex;
                return;
            }

            prop.intValue = layerIndex;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ── Utility: Layer Name Validation ────────────────────────────────────

        /// <summary>
        /// Checks whether <paramref name="layerIndex"/> has been given the
        /// expected name in Project Settings and logs a reminder if not.
        /// </summary>
        private static void WarnIfLayerUnnamed(int layerIndex, string expectedName)
        {
            string currentName = LayerMask.LayerToName(layerIndex);

            if (string.IsNullOrEmpty(currentName))
            {
                Debug.LogWarning(
                    $"[IronLegacy Setup] Layer {layerIndex} has no name. " +
                    $"Go to Edit ▶ Project Settings ▶ Tags and Layers and name " +
                    $"Layer {layerIndex} \"{expectedName}\" for the Debris sweep to work.");
            }
            else if (currentName != expectedName)
            {
                Debug.LogWarning(
                    $"[IronLegacy Setup] Layer {layerIndex} is named \"{currentName}\" " +
                    $"but expected \"{expectedName}\". " +
                    $"Rename it or change k_DebrisLayer in IronLegacySceneSetup.cs.");
            }
        }
    }
}
