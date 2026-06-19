# Smith — Idle

**com.lrtools.smith.idle** · Unity 6+  
Lightweight idle/offline progression system. Persist timed events across sessions via PlayerPrefs and dispatch them automatically on game startup or at runtime — no GameObject, no coroutine.

---

## Installation

### Via Git URL (Unity Package Manager)

1. Open **Window → Package Manager**
2. Click **+** → *Add package from git URL…*
3. Enter :
```
https://github.com/LucasRossignol/com.lrtools.smith.idle.git
```

### Via `manifest.json`

```json
{
  "dependencies": {
    "com.lrtools.smith.idle": "https://github.com/LucasRossignol/com.lrtools.smith.idle.git"
  }
}
```

---

## Concepts

| Concept | Rôle |
|---|---|
| `IdleEvent` | Classe de base sérialisable portant les données métier |
| `Idle` | Classe statique — persistance, lecture, dispatch |
| `IIdleReceiver` | Interface à implémenter pour recevoir les events |
| `BaseIdleReceiver` | `MonoBehaviour` de base avec auto-register/unregister |

**Cycle de vie :**
1. Au lancement (`BeforeSceneLoad`) — charge le cache PlayerPrefs et s'injecte dans le PlayerLoop Unity.
2. Après le chargement de la première scène (`AfterSceneLoad`) — dispatch immédiat des events déjà expirés.
3. À chaque frame — vérifie les timestamps en cours et dispatch dès expiration.
4. Après dispatch — l'entrée est supprimée automatiquement (one-shot).

---

## Quickstart

### 1. Définir un event

```csharp
using System;
using IdleSystem;

[Serializable]
public class ResourceIdleEvent : IdleEvent
{
    public string resourceName;
    public int amount;
}
```

### 2. Créer un receiver

```csharp
using IdleSystem;
using UnityEngine;

public class ResourceManager : BaseIdleReceiver
{
    // Register/Unregister automatique via BaseIdleReceiver (OnEnable/OnDisable)

    public override void OnIdleReceive(string key, IdleEvent idleEvent)
    {
        if (idleEvent is ResourceIdleEvent ev)
        {
            Debug.Log($"Idle '{key}' terminé : +{ev.amount} {ev.resourceName}");
        }
    }
}
```

### 3. Enregistrer un idle

```csharp
var ev = new ResourceIdleEvent { resourceName = "Gold", amount = 150 };

Idle.SetHours("gold_farm", ev, 2f);   // se déclenche dans 2 heures
```

---

## API Reference

### `Idle` — Écriture

| Méthode | Description |
|---|---|
| `Set(key, event, seconds)` | Déclenche après N secondes |
| `SetMinutes(key, event, minutes)` | Déclenche après N minutes |
| `SetHours(key, event, hours)` | Déclenche après N heures |
| `SetDays(key, event, days)` | Déclenche après N jours |
| `SetAt(key, event, DateTimeOffset)` | Déclenche à une date UTC précise |

> Si la clé existe déjà, elle est **écrasée**.

### `Idle` — Lecture / Suppression

| Méthode | Description |
|---|---|
| `TryGet(key, out event, out remaining)` | Lit l'event et le temps restant en secondes |
| `Has(key)` | Vérifie si une clé existe |
| `Remove(key)` | Supprime un idle manuellement |
| `Clear()` | Supprime tous les idles enregistrés |

### `Idle` — Receivers

| Méthode | Description |
|---|---|
| `Register(IIdleReceiver)` | Enregistre un receiver manuellement |
| `Unregister(IIdleReceiver)` | Désenregistre un receiver manuellement |

---

## `IIdleReceiver`

```csharp
public interface IIdleReceiver
{
    void OnIdleReceive(string key, IdleEvent idleEvent);
}
```

Implémentez cette interface sur n'importe quelle classe (y compris non-MonoBehaviour) et appelez `Idle.Register(this)` / `Idle.Unregister(this)` manuellement.

---

## `BaseIdleReceiver`

`MonoBehaviour` abstrait qui gère l'enregistrement automatiquement :

```csharp
public abstract class BaseIdleReceiver : MonoBehaviour, IIdleReceiver
{
    protected virtual void OnEnable()  => Idle.Register(this);
    protected virtual void OnDisable() => Idle.Unregister(this);

    public abstract void OnIdleReceive(string key, IdleEvent idleEvent);
}
```

Vous pouvez override `OnEnable`/`OnDisable` à condition d'appeler `base.OnEnable()` / `base.OnDisable()`.

---

## Persistance

Les données sont stockées dans **PlayerPrefs** sous deux clés internes :

| Clé PlayerPrefs | Contenu |
|---|---|
| `__idle_keys__` | Index JSON de toutes les clés actives |
| `__idle_e_{key}` | JSON de l'entrée (timestamp + event sérialisé) |

Les types concrets d'`IdleEvent` sont résolus via `AssemblyQualifiedName` + `JsonUtility`. Toute classe héritant d'`IdleEvent` doit être marquée `[Serializable]` et contenir uniquement des champs sérialisables par `JsonUtility`.

---

## License

MIT © [Lucas Rossignol](mailto:pro.lucasrossignol@gmail.com)