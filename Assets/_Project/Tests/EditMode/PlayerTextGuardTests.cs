using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Assemblies;

namespace Project.Assets._Project.Tests.EditMode
{
    // Player-facing text is a LocalizedString (rule ARCH-9 / UI13). This fails on any serialized string field in the game's
    // own code that isn't listed below, so new English can't slip past the translation tables. A field that holds no
    // player-facing text (an id, path, animator parameter, number format) goes on the list with the reason.
    public class PlayerTextGuardTests
    {
        private const string ProjectAssemblyPrefix = "Project.";
        private const string NamespacePrefix = "Project.Assets._Project._Scripts.";
        private const string BackingFieldStart = "<";
        private const string BackingFieldEnd = ">k__BackingField";

        // dev-only and Editor-only assemblies never reach players
        private static readonly string[] ExcludedAssemblySuffixes = { ".Editor", ".Tests.EditMode", ".Tests.PlayMode", ".DevTools" };

        private static readonly Dictionary<string, string> AllowedFields = new()
        {
            ["Settings.GameSettingsValues.LanguageCode"] = "saved locale code",
            ["Settings.GameSettingsValues.BindingOverridesJson"] = "saved rebinds",
            ["Settings.KeybindEntry.CompositePart"] = "Input System composite part name",
            ["Settings.KeybindEntry.ShareGroup"] = "rebind conflict group ids",
            ["Settings.SettingsData.SaveKey"] = "PlayerPrefs key",
            ["Settings.SettingsData.MasterVolumeParameter"] = "mixer parameter",
            ["Settings.SettingsData.MusicVolumeParameter"] = "mixer parameter",
            ["Settings.SettingsData.SfxVolumeParameter"] = "mixer parameter",
            ["Settings.SettingsData.UiVolumeParameter"] = "mixer parameter",
            ["Settings.SettingsData.VoiceVolumeParameter"] = "mixer parameter",
            ["Settings.SettingsData.KeyboardMouseGroup"] = "control scheme group",
            ["Settings.SettingsData.GamepadGroup"] = "control scheme group",
            ["Settings.SettingsData.KeyboardMouseRebindPaths"] = "control paths",
            ["Settings.SettingsData.GamepadRebindPaths"] = "control paths",
            ["Settings.SettingsData.ExcludedRebindPaths"] = "control paths",
            ["Settings.SettingsData.RebindCancelPath"] = "control path",
            ["Settings.SettingsData.MenuBackBinding"] = "control path",
            ["Settings.SettingsData.PreviousTabBinding"] = "control path",
            ["Settings.SettingsData.NextTabBinding"] = "control path",
            ["Languages.LanguageSettings.FallbackLocaleCode"] = "locale code",
            ["Languages.LanguageSettings.PseudoLocaleCode"] = "locale code",
            ["Languages.PlatformLanguage.PlatformCode"] = "Steam language code",
            ["Languages.PlatformLanguage.LocaleCode"] = "locale code",
            ["Cosmetics.CosmeticCatalog.SaveKey"] = "PlayerPrefs key",
            ["Input.InputReader._keyboardMouseControlScheme"] = "control scheme name",
            ["Input.InputReader._pauseActionName"] = "input action name",
            ["Networking.ConnectionSettings.SteamLobbyGameId"] = "Steam lobby data value",
            ["Networking.ConnectionSettings.SteamJoinFieldHint"] = "not shown: the join field uses JoinLobby.LobbyCodeHint",
            ["Networking.ConnectionSettings.Address"] = "network address",
            ["Networking.ConnectionSettings.ServerListenAddress"] = "network address",
            ["Networking.ConnectionSettings.LobbyFolderName"] = "folder name",
            ["Networking.ConnectionSettings.LocalRegionLabel"] = "local dev mode only, sent in lobby adverts",
            ["Networking.LobbyListing.Id"] = "lobby data",
            ["Networking.LobbyListing.Name"] = "typed by the host",
            ["Networking.LobbyListing.HostName"] = "player name",
            ["Networking.LobbyListing.MapName"] = "host-sent; built-in maps are named locally by MapKey",
            ["Networking.LobbyListing.MapKey"] = "map id",
            ["Networking.LobbyListing.Region"] = "country code",
            ["Networking.LobbyListing.Address"] = "network address",
            ["Networking.WorkshopSettings.MapTag"] = "Workshop tag",
            ["UI.ServerStarterUI._disconnectReasonFormat"] = "number/text layout format, no words",
            ["UI.ServerStarterUI._backActionName"] = "input action name",
            ["UI.Shared.KeyHintText._format"] = "fallback layout format; words come from its LocalizedString",
            ["UI.Shared.KeybindRow._unavailableText"] = "a dash, no words",
            ["UI.Shared.TabStepHintText._format"] = "layout format; words come from its LocalizedString",
            ["UI.HUD.AudioSettingsPage._percentFormat"] = "number format",
            ["UI.HUD.GameHUD._bleedOutLabelFormat"] = "number format",
            ["UI.HUD.GameHUD._abilityCooldownLabelFormat"] = "number format",
            ["UI.HUD.GameHUD._dropLabelFormat"] = "number format",
            ["UI.HUD.GameSettingsPage._sensitivityFormat"] = "number format",
            ["UI.HUD.GhostHUD._cooldownLabelFormat"] = "number format",
            ["UI.HUD.HostLobbyHUD._durationFormat"] = "time format",
            ["UI.HUD.JoinLobbyHUD._playersFormat"] = "number format",
            ["UI.HUD.JoinLobbyHUD._unknownPingFormat"] = "symbol, no words",
            ["UI.HUD.RescueHUD._markerLabelFormat"] = "number format",
            ["UI.HUD.VideoSettingsPage._resolutionFormat"] = "number format",
            ["UI.HUD.VideoSettingsPage._frameCapFormat"] = "number format",
            ["UI.HUD.VideoSettingsPage._fieldOfViewFormat"] = "number format",
            ["SceneFlow.GameScenes.LobbyScene"] = "scene name",
            ["SceneFlow.GameScenes.MainMenuScene"] = "scene name",
            ["SceneFlow.GameScenes.BundleMapScene"] = "scene name",
            ["SceneFlow.MapBounds._barrierLayerName"] = "layer name",
            ["SceneFlow.MapBounds._barrierName"] = "object name",
            ["SceneFlow.MapDefinition.Scene"] = "scene name",
            ["SceneFlow.Maps.MapBundleInfo.Id"] = "map id",
            ["SceneFlow.Maps.MapBundleInfo.DisplayName"] = "written by the map's maker",
            ["SceneFlow.Maps.MapBundleInfo.PreviewFileName"] = "file name",
            ["SceneFlow.Maps.MapBundleTarget.Name"] = "platform id",
            ["SceneFlow.Maps.MapBundleTarget.BuildTargetName"] = "build target id",
            ["SceneFlow.Maps.MapLibrarySettings.FolderName"] = "folder name",
            ["SceneFlow.Maps.MapLibrarySettings.BundleExtension"] = "file extension",
            ["SceneFlow.Maps.MapLibrarySettings.InfoExtension"] = "file extension",
            ["SceneFlow.Maps.MapLibrarySettings.PreviewSuffix"] = "file name suffix",
            ["SceneFlow.Maps.MapLibrarySettings.PreviewExtensions"] = "file extensions",
            ["SceneFlow.Maps.MapPlatformBundle.Platform"] = "platform id",
            ["SceneFlow.Maps.MapPlatformBundle.BundleFileName"] = "file name",
            ["SceneFlow.Maps.MapRoot._id"] = "map id",
            ["SceneFlow.Maps.MapRoot._displayName"] = "written by the map's maker",
            ["Player.PlayerAnimator._moveSpeedParameter"] = "animator parameter",
            ["Player.PlayerAnimator._verticalSpeedParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isGroundedParameter"] = "animator parameter",
            ["Player.PlayerAnimator._lifeStateParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isRescuingParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isCrouchingParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isSlidingParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isMantlingParameter"] = "animator parameter",
            ["Player.PlayerAnimator._attackParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isChargingAttackParameter"] = "animator parameter",
            ["Player.PlayerAnimator._lungeParameter"] = "animator parameter",
            ["Player.PlayerAnimator._isEmotingParameter"] = "animator parameter",
            ["Player.PlayerAnimator._attackLayerName"] = "animator layer",
            ["Player.PlayerAnimator._attackLayerIdleStateName"] = "animator state",
            ["Player.PlayerAnimator._emoteLayerName"] = "animator layer",
            ["Player.PlayerAnimator._emoteLayerIdleStateName"] = "animator state",
            ["Player.PlayerViewModel._viewModelLayerName"] = "layer name",
            ["Player.Voice.VoiceSettings.PushToTalkActionName"] = "input action name",
            ["Player.Voice.VoiceSettings.UnknownPeerNameFormat"] = "brief fallback until the name arrives; matches the host-made default name",
            ["Player.Emotes.EmoteData.AnimationTrigger"] = "animator trigger",
            ["Player.Abilities.AbilityData.AnimationTrigger"] = "animator trigger",
            ["Player.Abilities.Decoy._moveSpeedParameter"] = "animator parameter",
            ["Player.Abilities.Decoy._isGroundedParameter"] = "animator parameter",
            ["Managers.PlayerRegistry._defaultDisplayNameFormat"] = "made on the host and synced as the player's name (known L10N-3 limitation)"
        };

        [Test]
        public void SerializedStrings_AreAllowedOrLocalized()
        {
            var unlisted = GetSerializedStringFields().Where(field => !AllowedFields.ContainsKey(field)).ToList();

            Assert.IsEmpty(unlisted, "New serialized string fields. Use a LocalizedString for player-facing text, or add the field with a reason to "
                + $"{nameof(PlayerTextGuardTests)}.{nameof(AllowedFields)}:\n" + string.Join("\n", unlisted));
        }

        [Test]
        public void AllowedFields_StillExist()
        {
            var fields = GetSerializedStringFields().ToHashSet();
            var stale = AllowedFields.Keys.Where(field => !fields.Contains(field)).ToList();

            Assert.IsEmpty(stale, "Allowed fields that no longer exist; remove them from the list:\n" + string.Join("\n", stale));
        }

        private static IEnumerable<string> GetSerializedStringFields()
        {
            foreach (var assembly in CurrentAssemblies.GetLoadedAssemblies().Where(IsGameAssembly))
            {
                foreach (var type in assembly.GetTypes().Where(IsSerializedType))
                {
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                    foreach (var field in type.GetFields(flags).Where(field => IsStringType(field.FieldType) && IsSerialized(field)))
                    {
                        yield return $"{GetTypeName(type)}.{GetFieldName(field)}";
                    }
                }
            }
        }

        private static bool IsGameAssembly(Assembly assembly)
        {
            string name = assembly.GetName().Name;
            return name.StartsWith(ProjectAssemblyPrefix, StringComparison.Ordinal) && !ExcludedAssemblySuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal));
        }

        private static bool IsSerializedType(Type type) => typeof(UnityEngine.Object).IsAssignableFrom(type) || type.IsDefined(typeof(SerializableAttribute), false);

        private static bool IsStringType(Type type) => type == typeof(string) || type == typeof(string[]) || type == typeof(List<string>);

        private static bool IsSerialized(FieldInfo field)
        {
            if (field.IsDefined(typeof(NonSerializedAttribute), false)) return false;
            return field.IsDefined(typeof(SerializeField), false) || (field.IsPublic && !field.IsInitOnly);
        }

        private static string GetTypeName(Type type) => type.FullName.StartsWith(NamespacePrefix, StringComparison.Ordinal) ? type.FullName.Substring(NamespacePrefix.Length) : type.FullName;

        private static string GetFieldName(FieldInfo field)
        {
            string name = field.Name;
            if (!name.StartsWith(BackingFieldStart, StringComparison.Ordinal) || !name.EndsWith(BackingFieldEnd, StringComparison.Ordinal)) return name;
            return name.Substring(BackingFieldStart.Length, name.Length - BackingFieldStart.Length - BackingFieldEnd.Length);
        }
    }
}
