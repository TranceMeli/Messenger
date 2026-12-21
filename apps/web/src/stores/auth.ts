import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import type { AuthResponse, User } from '@weeoo/models'
import { getDeviceIdentifier, getDeviceName } from '@/lib/device'
import { api, apiClient } from '@/services/api'
import { useChatStore } from '@/stores/chat'
import { useMatchingStore } from '@/stores/matching'

export type AuthStatus = 'unknown' | 'authenticated' | 'anonymous'

/**
 * Sitzungszustand. Der Access Token liegt ausschließlich im Arbeitsspeicher dieses Stores
 * (nie in localStorage oder sessionStorage). Der Refresh Token ist ein HttpOnly-Cookie und für JS unsichtbar.
 */
export const useAuthStore = defineStore('auth', () => {
  const accessToken = ref<string | null>(null)
  const user = ref<User | null>(null)
  const deviceId = ref<string | null>(null)
  const status = ref<AuthStatus>('unknown')

  const isAuthenticated = computed(() => status.value === 'authenticated')

  let initPromise: Promise<void> | null = null

  function applyAuth(auth: AuthResponse) {
    accessToken.value = auth.accessToken
    user.value = auth.user
    deviceId.value = auth.deviceId
    status.value = 'authenticated'
  }

  function clearSession() {
    // Matching-Angaben gehören zum Konto und dürfen nicht im Speicher des Browsers bleiben.
    useMatchingStore().reset()
    // Nachrichten gehören ebenso zum Konto: Verbindung schließen, Verläufe verwerfen.
    useChatStore().reset()
    accessToken.value = null
    user.value = null
    deviceId.value = null
    status.value = 'anonymous'
  }

  /** Stellt beim App-Start (und nach einem Reload) die Sitzung per Refresh-Cookie wieder her. */
  function initialize(): Promise<void> {
    initPromise ??= apiClient.refresh().then((auth) => {
      if (auth) applyAuth(auth)
      else clearSession()
    })
    return initPromise
  }

  async function login(email: string, password: string) {
    const auth = await api.auth.login({
      email: email.trim(),
      password,
      platform: 'Web',
      deviceIdentifier: getDeviceIdentifier(),
      deviceName: getDeviceName(),
    })
    applyAuth(auth)
  }

  /**
   * Legt das Konto an. Mit Bestätigungspflicht (Vorgabe) gibt es noch keine Sitzung: Die Antwort ist `pending`, und
   * die Bestätigungsmail liegt im Postfach. Sonst ist man sofort angemeldet.
   */
  async function register(
    displayName: string,
    email: string,
    password: string,
  ): Promise<{ pending: true; email: string } | { pending: false }> {
    const auth = await api.auth.register({
      displayName: displayName.trim(),
      email: email.trim(),
      password,
      platform: 'Web',
      deviceIdentifier: getDeviceIdentifier(),
      deviceName: getDeviceName(),
    })
    if ('confirmationRequired' in auth) return { pending: true, email: auth.email }
    applyAuth(auth)
    return { pending: false }
  }

  async function logout() {
    try {
      await api.auth.logout()
    } catch {
      // Auch wenn der Server nicht erreichbar ist, beenden wir die lokale Sitzung.
    }
    clearSession()
  }

  function setDisplayName(displayName: string) {
    if (user.value) user.value = { ...user.value, displayName }
  }

  return {
    accessToken,
    user,
    deviceId,
    status,
    isAuthenticated,
    initialize,
    applyAuth,
    clearSession,
    login,
    register,
    logout,
    setDisplayName,
  }
})
