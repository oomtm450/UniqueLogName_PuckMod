using HarmonyLib;
using oomtm450PuckMod_UniqueLogName.SystemFunc;
using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace oomtm450PuckMod_UniqueLogName {
    /// <summary>
    /// Class containing the main code for the UniqueLogName patch.
    /// </summary>
    public class UniqueLogName : IPuckPlugin {
        #region Fields
        /// <summary>
        /// Harmony, harmony instance to patch the Puck's code.
        /// </summary>
        private static readonly Harmony _harmony = new Harmony(Constants.MOD_NAME);

        /// <summary>
        /// Bool, true if the mod has been patched in.
        /// </summary>
        private static bool _harmonyPatched = false;

        /// <summary>
        /// String, path of the chat log.
        /// </summary>
        private static string _chatLogPath = "";
        #endregion

        /// <summary>
        /// Class that patches the Client_SendChatMessageRpc event from ChatManager.
        /// </summary>
        [HarmonyPatch(typeof(ChatManager), "Client_SendChatMessageRpc")]
        public class ChatManager_Client_SendChatMessageRpc_Patch {
            [HarmonyPrefix]
            private static bool Prefix(string content, bool isQuickChat, bool isTeamChat, RpcParams rpcParams) {
                Player player = PlayerRegistry.GetPlayerByClientId(rpcParams.Receive.SenderClientId);
                if (player == null || !player)
                    return false;

                LogChat(player, content);

                return true;
            }
        }

        /// <summary>
        /// Class that patches the Client_RequestVoteKickRpc event from Player.
        /// This is the vote kick requested from the scoreboard, which starts the vote or votes yes if it is already running.
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.Client_RequestVoteKickRpc))]
        public class Player_Client_RequestVoteKickRpc_Patch {
            [HarmonyPrefix]
            private static bool Prefix(Player __instance, NetworkObjectReference targetPlayerReference, RpcParams rpcParams) {
                try {
                    // The game ignores the request if it was not sent by the owner of the player.
                    if (!__instance || rpcParams.Receive.SenderClientId != __instance.OwnerClientId)
                        return true;

                    Player targetPlayer = NetworkUtils.GetComponentFromNetworkObjectReference<Player>(targetPlayerReference);
                    string target = targetPlayer ? GetPlayerLogName(targetPlayer) : "unknown player";

                    LogChatEvent(__instance, $"requested vote kick of {target} using the scoreboard");
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(Player_Client_RequestVoteKickRpc_Patch)} Prefix().\n{ex}");
                }

                return true;
            }
        }

        /// <summary>
        /// Class that patches the Client_RequestForfeitRpc event from Player.
        /// This is the vote to forfeit requested from the pause menu, which starts the vote or votes yes if it is already running.
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.Client_RequestForfeitRpc))]
        public class Player_Client_RequestForfeitRpc_Patch {
            [HarmonyPrefix]
            private static bool Prefix(Player __instance, RpcParams rpcParams) {
                try {
                    // The game ignores the request if it was not sent by the owner of the player.
                    if (!__instance || rpcParams.Receive.SenderClientId != __instance.OwnerClientId)
                        return true;

                    LogChatEvent(__instance, $"requested vote to forfeit for team {__instance.Team} using the pause menu");
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(Player_Client_RequestForfeitRpc_Patch)} Prefix().\n{ex}");
                }

                return true;
            }
        }

        /// <summary>
        /// Class that patches the Client_RequestVoteCastRpc event from Player.
        /// This is the vote cast with the vote yes/no keys (F1/F2 by default).
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.Client_RequestVoteCastRpc))]
        public class Player_Client_RequestVoteCastRpc_Patch {
            [HarmonyPrefix]
            private static bool Prefix(Player __instance, int voteId, bool inFavour, RpcParams rpcParams) {
                try {
                    // The game ignores the request if it was not sent by the owner of the player.
                    if (!__instance || rpcParams.Receive.SenderClientId != __instance.OwnerClientId)
                        return true;

                    LogChatEvent(__instance, $"voted {(inFavour ? "yes" : "no")} on {GetVoteLogName(voteId)}");
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(Player_Client_RequestVoteCastRpc_Patch)} Prefix().\n{ex}");
                }

                return true;
            }
        }

        /// <summary>
        /// Method that patches the logs.
        /// </summary>
        private static void Patch(string logName, string chatLogName = "") {
            try {
                string logDirectoryPath = Path.GetDirectoryName(LogManager.LogFilePath);

                if (string.IsNullOrEmpty(chatLogName))
                    _chatLogPath = "";
                else
                    _chatLogPath = Path.Combine(logDirectoryPath, chatLogName);

                StreamWriter sw = new StreamWriter(Path.Combine(logDirectoryPath, logName), false, Encoding.UTF8) {
                    AutoFlush = true,
                };

                FieldInfo streamWriterFieldInfo = typeof(LogManager).GetField("streamWriter", BindingFlags.NonPublic | BindingFlags.Static);

                // LogManager writes to the stream under this lock, so the swap has to happen under it too.
                object logLock = typeof(LogManager).GetField("logLock", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) ?? new object();

                lock (logLock) {
                    StreamWriter oldSw = (StreamWriter)streamWriterFieldInfo.GetValue(null);

                    if (oldSw != null) {
                        oldSw.Close();
                        oldSw = null;
                    }

                    streamWriterFieldInfo.SetValue(null, sw);
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(Patch)}().\n{ex}");
                throw ex;
            }
        }

        /// <summary>
        /// Method that launches when the mod is being enabled.
        /// </summary>
        /// <returns>Bool, true if the mod successfully enabled.</returns>
        public bool OnEnable() {
            try {
                Logging.Log($"Enabling...");

                if (IsDedicatedServer())
                    _harmony.PatchAll();

                Patch(string.Format("Puck_{0:yyyy-MM-dd_HH-mm-ss}.log", DateTime.Now), string.Format("PuckChat_{0:yyyy-MM-dd_HH-mm-ss}.log", DateTime.Now));

                Logging.Log($"Enabled.");

                _harmonyPatched = true;
                return true;
            }
            catch (Exception ex) {
                Logging.LogError($"Failed to enable.\n{ex}");
                return false;
            }
        }

        /// <summary>
        /// Method that launches when the mod is being disabled.
        /// </summary>
        /// <returns>Bool, true if the mod successfully disabled.</returns>
        public bool OnDisable() {
            try {
                if (!_harmonyPatched)
                    return true;

                Logging.Log($"Disabling...");

                if (IsDedicatedServer())
                    _harmony.UnpatchSelf();

                Patch(Path.GetFileName(LogManager.LogFilePath));

                Logging.Log($"Disabled.");

                _harmonyPatched = false;
                return true;
            }
            catch (Exception ex) {
                Logging.LogError($"Failed to disable.\n{ex}");
                return false;
            }
        }

        private static void LogChat(Player player, string message) {
            LogChatEvent(player, $"sent message \"{message}\"");
        }

        /// <summary>
        /// Method that writes something a player did to the chat log.
        /// </summary>
        /// <param name="player">Player, player that did the action.</param>
        /// <param name="action">String, what the player did.</param>
        private static void LogChatEvent(Player player, string action) {
            File.AppendAllText(_chatLogPath, $"{DateTime.UtcNow} {GetPlayerLogName(player)} {action}\n");
        }

        /// <summary>
        /// Function that returns how a player is written in the chat log.
        /// </summary>
        /// <param name="player">Player, player to write.</param>
        /// <returns>String, number, username, client Id and Steam Id of the player.</returns>
        private static string GetPlayerLogName(Player player) {
            return $"#{player.Number} {player.Username} ({player.OwnerClientId}) [{player.SteamId}]";
        }

        /// <summary>
        /// Function that returns how a vote is written in the chat log.
        /// </summary>
        /// <param name="voteId">Int, Id of the vote.</param>
        /// <returns>String, title of the vote without its rich text tags, followed by its data if there is any (Steam Id of the target for a kick).</returns>
        private static string GetVoteLogName(int voteId) {
            if (!VoteRegistry.TryGetVote(voteId, out VoteState vote))
                return $"vote {voteId} that is not running";

            string title = Regex.Replace(vote.Title.ToString(), @"</?(color|player)(=[^>]*)?>", "");
            string data = vote.Data.ToString();

            return string.IsNullOrEmpty(data) ? $"vote \"{title}\"" : $"vote \"{title}\" [{data}]";
        }

        public static T GetPrivateField<T>(Type typeContainingField, object instanceOfType, string fieldName) {
            if (instanceOfType == null)
                return (T)typeContainingField.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static).GetValue(instanceOfType);
            else
                return (T)typeContainingField.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(instanceOfType);
        }

        /// <summary>
        /// Function that returns true if the instance is a dedicated server.
        /// </summary>
        /// <returns>Bool, true if this is a dedicated server.</returns>
        public static bool IsDedicatedServer() {
            return SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        }
    }
}
