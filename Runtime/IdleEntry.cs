using LRT.Smith.Idle;
using System;

namespace LRT.Smith.Idle
{
    /// <summary>
    /// Entrée stockée en PlayerPrefs.
    /// Contient le timestamp d'expiration (Unix UTC, secondes) et l'événement sérialisé.
    /// </summary>
    [Serializable]
    internal class IdleEntry
    {
        /// <summary>Timestamp Unix UTC (secondes) auquel l'événement doit se déclencher.</summary>
        public long triggerTimestamp;

        /// <summary>Nom du type concret de IdleEvent (pour la désérialisation polymorphe).</summary>
        public string eventType;

        /// <summary>JSON de l'objet IdleEvent concret.</summary>
        public string eventJson;

        /// <summary>Indique si cet événement a déjà été dispatché pendant cette session.</summary>
        [NonSerialized]
        public bool dispatched;
    }
}