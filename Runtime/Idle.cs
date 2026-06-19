using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace LRT.Smith.Idle
{
    /// <summary>
    /// Classe statique gérant la persistance et le dispatch des événements idle.
    ///
    /// Cycle de vie :
    ///  - Au démarrage du jeu (<see cref="RuntimeInitializeOnLoadMethod"/>), elle scanne
    ///    tous les PlayerPrefs enregistrés et s'injecte dans le PlayerLoop Unity pour Update.
    ///  - À chaque frame, elle vérifie si des timestamps ont expiré et notifie les receivers.
    ///  - Elle n'alloue pas de GameObject ; l'injection PlayerLoop est nettoyée à Domain Reload.
    /// </summary>
    public static class Idle
    {
        // ─── Constantes ──────────────────────────────────────────────────────────

        private const string IndexPrefKey = "__idle_keys__";
        private const string EntryPrefPrefix = "__idle_e_";

        // ─── État interne ─────────────────────────────────────────────────────────

        private static readonly List<IIdleReceiver> _receivers = new();
        private static readonly Dictionary<string, IdleEntry> _runtimeCache = new();
        private static bool _initialized;

        // ─── Initialisation automatique ──────────────────────────────────────────

        /// <summary>
        /// Appelé avant la première scène : charge le cache et injecte le PlayerLoop.
        /// Le dispatch initial est volontairement absent ici — les MonoBehaviour
        /// n'ont pas encore eu le temps de s'enregistrer.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            LoadAllEntriesIntoCache();
            InjectPlayerLoop();

            Debug.Log($"[Idle] Initialized with {_runtimeCache.Count} pending entries.");
        }

        /// <summary>
        /// Appelé après le chargement de la première scène : tous les Awake/OnEnable
        /// ont été exécutés, les BaseIdleReceiver sont donc déjà enregistrés.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitialCheck()
        {
            UpdateIdleSystem();
        }

        // ─── API publique — Enregistrement receivers ──────────────────────────────

        /// <summary>Enregistre un receiver pour recevoir les dispatches idle.</summary>
        public static void Register(IIdleReceiver receiver)
        {
            if (receiver != null && !_receivers.Contains(receiver))
                _receivers.Add(receiver);
        }

        /// <summary>Désenregistre un receiver.</summary>
        public static void Unregister(IIdleReceiver receiver)
        {
            _receivers.Remove(receiver);
        }

        // ─── API publique — Écriture / Lecture ────────────────────────────────────

        /// <summary>
        /// Enregistre un événement idle qui se déclenchera après <paramref name="delaySeconds"/> secondes.
        /// Si la clé existe déjà elle est écrasée.
        /// </summary>
        /// <param name="key">Clé unique identifiant cet idle.</param>
        /// <param name="idleEvent">L'événement à sauvegarder (doit être [Serializable]).</param>
        /// <param name="delaySeconds">Délai en secondes avant le déclenchement.</param>
        public static void Set(string key, IdleEvent idleEvent, float delaySeconds)
        {
            long triggerTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)delaySeconds;

            var entry = new IdleEntry
            {
                triggerTimestamp = triggerTimestamp,
                eventType = idleEvent.GetType().AssemblyQualifiedName,
                eventJson = JsonUtility.ToJson(idleEvent),
                dispatched = false
            };

            _runtimeCache[key] = entry;
            PersistEntry(key, entry);
            AddKeyToIndex(key);
        }

        /// <summary>Enregistre un idle qui se déclenchera après <paramref name="minutes"/> minutes.</summary>
        public static void SetMinutes(string key, IdleEvent idleEvent, float minutes)
            => Set(key, idleEvent, minutes * 60f);

        /// <summary>Enregistre un idle qui se déclenchera après <paramref name="hours"/> heures.</summary>
        public static void SetHours(string key, IdleEvent idleEvent, float hours)
            => Set(key, idleEvent, hours * 3600f);

        /// <summary>Enregistre un idle qui se déclenchera après <paramref name="days"/> jours.</summary>
        public static void SetDays(string key, IdleEvent idleEvent, float days)
            => Set(key, idleEvent, days * 86400f);

        /// <summary>Enregistre un idle qui se déclenchera à une date/heure UTC précise.</summary>
        public static void SetAt(string key, IdleEvent idleEvent, DateTimeOffset triggerAt)
        {
            float delay = (float)(triggerAt - DateTimeOffset.UtcNow).TotalSeconds;
            Set(key, idleEvent, Mathf.Max(0f, delay));
        }

        /// <summary>
        /// Lit l'entrée associée à une clé.
        /// </summary>
        /// <param name="key">La clé à lire.</param>
        /// <param name="idleEvent">L'événement désérialisé, ou null si la clé n'existe pas.</param>
        /// <param name="remainingSeconds">Secondes restantes avant expiration (négatif = déjà expiré).</param>
        /// <returns>True si la clé existe.</returns>
        public static bool TryGet(string key, out IdleEvent idleEvent, out float remainingSeconds)
        {
            if (_runtimeCache.TryGetValue(key, out var entry))
            {
                idleEvent = DeserializeEvent(entry);
                remainingSeconds = entry.triggerTimestamp - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                return true;
            }

            idleEvent = null;
            remainingSeconds = 0f;
            return false;
        }

        /// <summary>Supprime une entrée idle (PlayerPrefs + cache runtime).</summary>
        public static void Remove(string key)
        {
            if (!_runtimeCache.ContainsKey(key)) return;

            _runtimeCache.Remove(key);
            PlayerPrefs.DeleteKey(EntryPrefPrefix + key);
            RemoveKeyFromIndex(key);
            PlayerPrefs.Save();

            Debug.Log("[Idle] Entry removed: " + key);
        }

        /// <summary>Supprime toutes les entrées idle.</summary>
        public static void Clear()
        {
            foreach (var key in new List<string>(_runtimeCache.Keys))
                Remove(key);
        }

        public static bool Has(string key)
        {
            if (string.IsNullOrEmpty(key)) 
                return false;
            
            return _runtimeCache.ContainsKey(key);
        }

        // ─── Boucle d'update ──────────────────────────────────────────────────────

        /// <summary>
        /// Injecte une étape personnalisée dans le PlayerLoop Unity
        /// pour ne pas avoir besoin d'un MonoBehaviour.
        /// </summary>
        private static void InjectPlayerLoop()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();

            // On s'insère dans la sous-système Update standard
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type == typeof(Update))
                {
                    var updateSystem = loop.subSystemList[i];
                    var subSystems = updateSystem.subSystemList;
                    Array.Resize(ref subSystems, subSystems.Length + 1);

                    subSystems[^1] = new PlayerLoopSystem
                    {
                        type = typeof(Idle),
                        updateDelegate = OnPlayerLoopUpdate
                    };

                    updateSystem.subSystemList = subSystems;
                    loop.subSystemList[i] = updateSystem;
                    break;
                }
            }

            PlayerLoop.SetPlayerLoop(loop);
        }

        private static void OnPlayerLoopUpdate()
        {
            UpdateIdleSystem();
        }

        private static void UpdateIdleSystem()
        {
            CheckAndDispatch();
            FlushPendingRemovals();
        }

        // ─── Dispatch ─────────────────────────────────────────────────────────────

        private static void CheckAndDispatch()
        {
            if (_runtimeCache.Count == 0) 
                return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            foreach (var kvp in _runtimeCache)
            {
                var entry = kvp.Value;
                
                if (entry.dispatched) 
                    continue;
                
                if (now < entry.triggerTimestamp) 
                    continue;

                entry.dispatched = true;
                string key = kvp.Key;
                IdleEvent ev = DeserializeEvent(entry);

                DispatchToReceivers(key, ev);

                // Supprime l'entrée après dispatch pour éviter les re-déclenchements
                ScheduleRemoval(key);
            }
        }

        // Removal différé pour éviter de modifier le dict pendant l'itération
        private static readonly List<string> _pendingRemovals = new();

        private static void ScheduleRemoval(string key)
        {
            _pendingRemovals.Add(key);
        }

        // Appelé en début d'update pour purger les clés schedulées
        private static void FlushPendingRemovals()
        {
            if (_pendingRemovals.Count == 0) 
                return;

            foreach (var key in _pendingRemovals)
                Remove(key);

            _pendingRemovals.Clear();
        }

        // Version correcte de OnPlayerLoopUpdate avec flush propre
        // (remplace l'ancienne, voir note en bas de fichier)

        private static void DispatchToReceivers(string key, IdleEvent ev)
        {
            if (_receivers.Count == 0)
            {
                Debug.LogWarning($"[Idle] Événement '{key}' expiré mais aucun receiver enregistré.");
                return;
            }

            for (int i = _receivers.Count - 1; i >= 0; i--)
            {
                try
                {
                    _receivers[i].OnIdleReceive(key, ev);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Idle] Exception dans receiver {_receivers[i]} : {e}");
                }
            }
        }

        // ─── Sérialisation / Désérialisation ─────────────────────────────────────

        private static IdleEvent DeserializeEvent(IdleEntry entry)
        {
            if (string.IsNullOrEmpty(entry.eventType) || string.IsNullOrEmpty(entry.eventJson))
                return new IdleEvent();

            Type type = Type.GetType(entry.eventType);
            if (type == null)
            {
                Debug.LogWarning($"[Idle] Type introuvable : {entry.eventType}. Retour IdleEvent de base.");
                return new IdleEvent();
            }

            return (IdleEvent)JsonUtility.FromJson(entry.eventJson, type);
        }

        // ─── Persistance PlayerPrefs ──────────────────────────────────────────────

        private static void PersistEntry(string key, IdleEntry entry)
        {
            var wrapper = new IdleEntryWrapper { entry = entry };
            PlayerPrefs.SetString(EntryPrefPrefix + key, JsonUtility.ToJson(wrapper));
            PlayerPrefs.Save();
        }

        private static void LoadAllEntriesIntoCache()
        {
            _runtimeCache.Clear();

            string indexJson = PlayerPrefs.GetString(IndexPrefKey, "{}");
            var index = JsonUtility.FromJson<IdleKeyIndex>(indexJson);
            if (index?.keys == null) return;

            foreach (var key in index.keys)
            {
                string prefKey = EntryPrefPrefix + key;
                if (!PlayerPrefs.HasKey(prefKey)) continue;

                string json = PlayerPrefs.GetString(prefKey);
                var wrapper = JsonUtility.FromJson<IdleEntryWrapper>(json);
                if (wrapper?.entry != null)
                    _runtimeCache[key] = wrapper.entry;
            }
        }

        private static void AddKeyToIndex(string key)
        {
            var index = LoadIndex();

            if (!index.keys.Contains(key))
                index.keys.Add(key);

            SaveIndex(index);
        }

        private static void RemoveKeyFromIndex(string key)
        {
            var index = LoadIndex();
            index.keys.Remove(key);
            SaveIndex(index);
        }

        private static IdleKeyIndex LoadIndex()
        {
            string json = PlayerPrefs.GetString(IndexPrefKey, "{}");
            var index = JsonUtility.FromJson<IdleKeyIndex>(json);
            if (index == null) index = new IdleKeyIndex();
            if (index.keys == null) index.keys = new List<string>();
            return index;
        }

        private static void SaveIndex(IdleKeyIndex index)
        {
            PlayerPrefs.SetString(IndexPrefKey, JsonUtility.ToJson(index));
        }

        // ─── Types internes de sérialisation ─────────────────────────────────────

        [Serializable]
        private class IdleKeyIndex
        {
            public List<string> keys = new();
        }

        /// Wrapper nécessaire car JsonUtility ne sérialise pas les classes racines sans champ nommé
        [Serializable]
        private class IdleEntryWrapper
        {
            public IdleEntry entry;
        }
    }
}

/*
 * NOTE — Update corrigé (PlayerLoop flush) :
 *
 * La méthode OnPlayerLoopUpdate ci-dessus appelle CheckAndDispatch() qui peut
 * scheduler des removals. Pour les purger proprement à la frame suivante,
 * remplacez OnPlayerLoopUpdate par :
 *
 *   private static void OnPlayerLoopUpdate()
 *   {
 *       FlushPendingRemovals();
 *       CheckAndDispatch();
 *   }
 *
 * C'est volontairement laissé en commentaire pour que vous puissiez choisir
 * si vous voulez supprimer l'entrée après dispatch ou la conserver.
 */