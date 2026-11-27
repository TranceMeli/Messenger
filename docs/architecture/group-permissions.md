# Rechte in Gruppen

Alle Rechte einer Gruppe stehen an genau einer Stelle: `GroupPermissions` in `backend/Messenger.Domain/Groups`. Endpunkte prüfen **Rechte, nie Rollen**, und gehen dabei immer durch `IGroupAuthorizer`. Das Frontend darf Schaltflächen ausblenden, durchgesetzt wird aber nur auf dem Server (Prompt 5.4).

## Matrix

| Recht | Mitglied | Moderator | Admin |
|---|:-:|:-:|:-:|
| Gruppe und Mitglieder sehen (`ViewGroup`) | ✓ | ✓ | ✓ |
| Gruppe verlassen (`Leave`) | ✓ | ✓ | ✓ |
| Stummschalten (`Mute`) | ✓ | ✓ | ✓ |
| Mitglied melden (`ReportMember`) | ✓ | ✓ | ✓ |
| Meldungen sehen (`ViewReports`) | | ✓ | ✓ |
| Über Meldungen entscheiden (`ResolveReports`) | | ✓ | ✓ |
| Mitglieder entfernen (`RemoveMembers`) | | ✓ | ✓ |
| Nachrichten anderer im Gruppenchat löschen (`DeleteMessages`) | | ✓ | ✓ |
| Name und Beschreibung ändern (`EditGroupInfo`) | | | ✓ |
| Moderatoren ernennen und entziehen (`ManageRoles`) | | | ✓ |

## Regeln gegen andere Mitglieder

- **Nur gegen eine niedrigere Rolle.** Moderatoren treffen Mitglieder, Admins treffen Moderatoren und Mitglieder. Admins untereinander, Moderatoren untereinander und Maßnahmen gegen sich selbst sind ausgeschlossen (`CanActOn`).
- **Rollen vergeben nur Admins**, nur zwischen Mitglied und Moderator. So entsteht nie ein zweiter Admin. Ein Admin wechselt nur über die Nachfolgeregel beim Austritt (`CanChangeRole`).

## Antworten des Servers

| Situation | Antwort |
|---|---|
| Nicht angemeldet | 401 |
| Kein aktives Mitglied (Fremder, ausgetreten, entfernt, Gruppe unbekannt) | **404**, immer mit derselben Meldung. Niemand erfährt, ob es die Gruppe gibt. |
| Aktives Mitglied, aber ohne das Recht | 403 |
| Zielmitglied nicht aktiv in der Gruppe | 404 |
| Maßnahme gegen gleiche oder höhere Rolle, oder gegen sich selbst | 403 |

## Verwendung in neuen Endpunkten

```csharp
var access = await authorizer.RequireAsync(userId, groupId, GroupPermission.EditGroupInfo, ct);
if (!access.IsSuccess) return access.Error!.ToActionResult();
```

Für Maßnahmen gegen ein Mitglied `RequireOnMemberAsync(userId, groupId, targetUserId, permission, ct)` nutzen. Es prüft Recht, Rollenhierarchie und Zielmitgliedschaft in einem Schritt.

`GET /api/groups/{id}/permissions` liefert dem Frontend die eigene Rolle und Rechte, damit es Schaltflächen passend zeigt.

## Verlassen und Stummschalten

| Endpunkt | Recht | Antwort |
|---|---|---|
| `POST /api/groups/{id}/leave` | `Leave` | 204, danach 404 für diese Gruppe |
| `PUT /api/groups/{id}/mute` mit `{ "muted": true }` | `Mute` | 204, wiederholbar |

Verlässt ein Admin die Gruppe, wird ein Moderator Admin (der dienstälteste), sonst das dienstälteste Mitglied. Bei gleichem Beitrittsdatum entscheidet die Mitglieds-ID. Das letzte Mitglied archiviert die Gruppe (Status `Archived`), gelöscht wird nichts. Wer verlassen hat, wird nie wieder automatisch zugeordnet.

## Detail und Verwaltung

| Endpunkt | Recht | Antwort |
|---|---|---|
| `GET /api/groups/{id}` | `ViewGroup` | 200 mit Mitgliedern und eigenen Rechten |
| `PUT /api/groups/{id}` mit `{ name, description }` | `EditGroupInfo` | 204, 400 bei leerem oder zu langem Namen |
| `PUT /api/groups/{id}/members/{userId}/role` mit `{ role }` | `ManageRoles` | 204, 403 gegen sich selbst oder andere Admins, 400 bei „Admin“ |
| `DELETE /api/conversations/{id}/messages/{seq}` (Gruppenchat, fremde Nachricht) | `DeleteMessages` und `CanActOn` | 204, 403 gegen Admins, andere Moderatoren oder bei fehlendem Recht |

Die Mitgliederliste enthält Bio, Sprache und Zeitzone nur, wenn das Mitglied sie in seinem Profil freigegeben hat.
