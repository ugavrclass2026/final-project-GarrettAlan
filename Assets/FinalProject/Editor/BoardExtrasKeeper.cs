using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FinalProject.Editor
{
    /// <summary>
    /// Keeps hand edits to Board Extras (Task 31 Step 11) in <see cref="BoardBuilder.ExtrasPrefabPath"/>
    /// instead of in the scene.
    ///
    /// Why: Board Extras is nested in Board.prefab. Editing Board > Board Extras in the scene (moving a
    /// pad or its Target, adding, deleting or renaming one) without opening it in context stores the
    /// edit as an override on the scene's Board instance. Every board rebuild gives the nested Board
    /// Extras new file ids, which orphans those overrides, and a scene rebuild writes a new scene: either
    /// way the edits were lost. So, whenever a scene is saved and before every board rebuild, every
    /// override under a Board Extras instance is applied to BoardExtras.prefab, the one file the
    /// builders never overwrite. Overrides on the Board Extras root itself (its place under the board)
    /// stay with the board and are left alone.
    /// </summary>
    [InitializeOnLoad]
    public static class BoardExtrasKeeper
    {
        static BoardExtrasKeeper()
        {
            EditorSceneManager.sceneSaving += (scene, _) => SaveToPrefab(scene);
        }

        /// <summary>Applies Board Extras edits in every loaded scene to the prefab. Returns how many were applied.</summary>
        public static int SaveAllLoadedScenes()
        {
            var applied = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
                applied += SaveToPrefab(SceneManager.GetSceneAt(i));
            return applied;
        }

        /// <summary>Applies every override under a Board Extras instance in the scene to BoardExtras.prefab.</summary>
        public static int SaveToPrefab(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || EditorApplication.isPlayingOrWillChangePlaymode)
                return 0;
            var path = BoardBuilder.ExtrasPrefabPath;
            var applied = 0;
            foreach (var extras in scene.GetRootGameObjects()
                         .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                         .Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)
                                     && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == path)
                         .ToList())
            {
                var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(extras.gameObject);
                if (outer == null)
                    continue;
                bool Inside(Transform t) => t != null && t != extras && t.IsChildOf(extras);

                foreach (var o in PrefabUtility.GetRemovedGameObjects(outer)
                             .Where(o => o.parentOfRemovedGameObjectInInstance != null
                                         && (o.parentOfRemovedGameObjectInInstance.transform == extras
                                             || Inside(o.parentOfRemovedGameObjectInInstance.transform))))
                {
                    o.Apply(path, InteractionMode.AutomatedAction);
                    applied++;
                }
                foreach (var o in PrefabUtility.GetAddedGameObjects(outer)
                             .Where(o => o.instanceGameObject != null && Inside(o.instanceGameObject.transform)))
                {
                    o.Apply(path, InteractionMode.AutomatedAction);
                    applied++;
                }
                foreach (var o in PrefabUtility.GetRemovedComponents(outer)
                             .Where(o => o.containingInstanceGameObject != null && Inside(o.containingInstanceGameObject.transform)))
                {
                    o.Apply(path, InteractionMode.AutomatedAction);
                    applied++;
                }
                foreach (var o in PrefabUtility.GetAddedComponents(outer)
                             .Where(o => o.instanceComponent != null && Inside(o.instanceComponent.transform)))
                {
                    o.Apply(path, InteractionMode.AutomatedAction);
                    applied++;
                }
                foreach (var o in PrefabUtility.GetObjectOverrides(outer, false)
                             .Where(o => Inside(TransformOf(o.instanceObject))))
                {
                    o.Apply(path, InteractionMode.AutomatedAction);
                    applied++;
                }
            }
            if (applied > 0)
                Debug.Log($"[BoardExtrasKeeper] Saved {applied} Board Extras edit(s) from scene '{scene.name}' into {path} (Task 31).");
            return applied;
        }

        static Transform TransformOf(Object o) => o switch
        {
            Component c => c.transform,
            GameObject g => g.transform,
            _ => null,
        };
    }
}
