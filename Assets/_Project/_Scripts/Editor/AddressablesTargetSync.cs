using UnityEditor;
using UnityEditor.Build;
using UnityEngine.AddressableAssets.Initialization;

namespace Project.Assets._Project._Scripts.Editor
{
    // Addressables works out its bundle paths from the Editor's active platform and caches them until a script reload,
    // so a second platform built in one go would get the first one's paths and ship without its translations.
    // Runs before every player build, including Unity's own Build window.
    public class AddressablesTargetSync : BuildPlayerProcessor
    {
        // the Addressables package builds its content at order 1
        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            var target = buildPlayerContext.BuildPlayerOptions.target;
            if (EditorUserBuildSettings.activeBuildTarget != target &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target))
            {
                throw new BuildFailedException($"The Editor couldn't switch to {target}, so its Addressables content can't be built.");
            }

            AddressablesRuntimeProperties.ClearCachedPropertyValues();
        }
    }
}
