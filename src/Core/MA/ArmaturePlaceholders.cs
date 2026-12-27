// SPDX-License-Identifier: AGPL-3.0-or-later
using UnityEngine;
using UnityEngine.SceneManagement;
using nadena.dev.ndmf.preview;

namespace MofuRun
{
    internal partial class SceneBinding
    {
        // Each editor scene owns the hidden bones used by MA's job arrays.
        // The placeholder hierarchy must never enter the avatar itself.
        Transform armaturePlaceholders;
        internal static Transform ArmaturePlaceholders()
        {
            var binding=Current;
            var preview=NDMFPreviewSceneManager.GetPreviewScene();
            if(!binding.armaturePlaceholders)
                binding.armaturePlaceholders=new GameObject("Armature Lock Placeholders")
                    { hideFlags=HideFlags.HideAndDontSave }.transform;
            var root=binding.armaturePlaceholders.gameObject;
            if(root.scene!=preview) SceneManager.MoveGameObjectToScene(root,preview);
            return root.transform;
        }
    }
}
