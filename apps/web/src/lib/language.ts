import { isLocale, locale, setLocale, STORAGE_KEY, type Locale } from '@weeoo/i18n'
import { api } from '@/services/api'
import { useAuthStore } from '@/stores/auth'

/**
 * Stellt die Sprache um und gibt sie, wenn jemand angemeldet ist, an das Profil weiter. Die Wahl im Browser gilt
 * sofort und bleibt auch ohne Konto erhalten. Das Profil merkt sie sich, damit der Server (Meldungen, Mitteilungen)
 * dieselbe Sprache nutzt.
 */
export async function chooseLanguage(next: Locale): Promise<void> {
  setLocale(next)
  if (useAuthStore().isAuthenticated) await reconcileLanguage()
}

/** Ob in diesem Browser jemand die Sprache selbst gewählt hat (nicht nur die Browsersprache erkannt wurde). */
function chosenHere(): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) !== null
  } catch {
    return false
  }
}

/**
 * Gleicht die Sprache dieses Browsers mit dem Profil ab, nach der Anmeldung und nach jedem Wechsel:
 * - Wurde hier selbst eine Sprache gewählt, gilt sie und wird ins Profil geschrieben, falls sie dort anders steht.
 * - Sonst (neuer Browser, nur erkannt) übernimmt der Browser die Sprache aus dem Profil. So bleibt sie über
 *   Geräte hinweg gleich.
 * Fehler (offline, abgemeldet) sind hier unwichtig: Der nächste Abgleich holt es nach.
 */
export async function reconcileLanguage(): Promise<void> {
  try {
    const profile = await api.profile.getMine()
    if (!chosenHere()) {
      if (isLocale(profile.language) && profile.language !== locale.value)
        setLocale(profile.language)
      return
    }
    if (profile.language === locale.value) return
    await api.profile.updateMine({
      displayName: profile.displayName,
      bio: profile.bio,
      language: locale.value,
      timeZone: profile.timeZone,
      showBio: profile.showBio,
      showLanguageAndTimeZone: profile.showLanguageAndTimeZone,
      showLastSeen: profile.showLastSeen,
    })
  } catch {
    // siehe oben
  }
}
