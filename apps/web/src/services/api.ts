import { createApi, createApiClient } from '@weeoo/api-client'
import { useAuthStore } from '@/stores/auth'

/**
 * Zentrale API-Instanz der Web-App. Die Store-Zugriffe passieren bewusst lazy in den Callbacks,
 * damit Pinia beim Import dieses Moduls noch nicht aktiv sein muss.
 */
export const apiClient = createApiClient({
  baseURL: import.meta.env.VITE_API_BASE_URL ?? '',
  getAccessToken: () => useAuthStore().accessToken,
  onSessionRefreshed: (auth) => useAuthStore().applyAuth(auth),
  onSessionExpired: () => useAuthStore().clearSession(),
})

export const api = createApi(apiClient.http)
