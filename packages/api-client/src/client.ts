import axios, { AxiosError, type AxiosInstance, type InternalAxiosRequestConfig } from 'axios'
import { createTranslator, locale } from '@weeoo/i18n'
import type { ApiProblem, AuthResponse } from '@weeoo/models'

const t = createTranslator({
  de: {
    offline: 'Keine Verbindung zum Server. Bitte prüfe deine Internetverbindung.',
    failed: 'Die Anfrage ist fehlgeschlagen.',
    unexpected: 'Es ist ein unerwarteter Fehler aufgetreten.',
  },
  en: {
    offline: 'No connection to the server. Please check your internet connection.',
    failed: 'The request failed.',
    unexpected: 'An unexpected error occurred.',
  },
})

/** Header, den die API für cookie-basierte Endpunkte als CSRF-Schutz verlangt (ADR-001). */
export const CSRF_HEADER = 'X-WeeOo-Csrf'

export interface SessionHandlers {
  /** Liefert den aktuellen Access Token (liegt nur im Arbeitsspeicher). */
  getAccessToken: () => string | null
  /** Wird nach jedem erfolgreichen Refresh aufgerufen. */
  onSessionRefreshed: (auth: AuthResponse) => void
  /** Wird aufgerufen, wenn der Refresh endgültig scheitert. Die Sitzung ist dann beendet. */
  onSessionExpired: () => void
}

export interface ApiClientOptions extends SessionHandlers {
  baseURL?: string
  /** Wartezeit vor einem zweiten Refresh-Versuch, falls ein anderer Tab gleichzeitig rotiert hat. */
  refreshRetryDelayMs?: number
  /** Austauschbar für Tests. */
  adapter?: AxiosInstance['defaults']['adapter']
}

declare module 'axios' {
  interface AxiosRequestConfig {
    /** Intern: Anfrage wurde nach einem Refresh schon einmal wiederholt. */
    _retried?: boolean
    /** Intern: bei 401 nicht automatisch refreshen (z. B. der Refresh-Aufruf selbst). */
    _skipAuthRefresh?: boolean
  }
}

type RetriableConfig = InternalAxiosRequestConfig

export interface ApiClient {
  http: AxiosInstance
  /** Holt per Cookie einen neuen Access Token. Parallele Aufrufe teilen sich eine Anfrage. */
  refresh: () => Promise<AuthResponse | null>
}

/**
 * Erzeugt den HTTP-Client. Kümmert sich um das Bearer-Token und um das automatische Erneuern bei 401:
 * genau ein Refresh gleichzeitig, danach wird die ursprüngliche Anfrage einmal wiederholt.
 */
export function createApiClient(options: ApiClientOptions): ApiClient {
  const http = axios.create({
    baseURL: options.baseURL ?? '',
    withCredentials: true,
    headers: { 'Content-Type': 'application/json' },
    adapter: options.adapter,
  })

  let refreshing: Promise<AuthResponse | null> | null = null

  async function doRefresh(attempt = 1): Promise<AuthResponse | null> {
    try {
      const response = await http.post<AuthResponse>(
        '/api/auth/refresh',
        {},
        { headers: { [CSRF_HEADER]: '1' }, _skipAuthRefresh: true },
      )
      options.onSessionRefreshed(response.data)
      return response.data
    } catch (error) {
      const status = (error as AxiosError).response?.status
      // Ein anderer Tab kann gerade rotiert haben. Der Cookie ist dann schon neu, ein zweiter Versuch klappt.
      if (status === 401 && attempt === 1) {
        await new Promise((resolve) => setTimeout(resolve, options.refreshRetryDelayMs ?? 300))
        return doRefresh(2)
      }
      return null
    }
  }

  function refresh(): Promise<AuthResponse | null> {
    refreshing ??= doRefresh().finally(() => {
      refreshing = null
    })
    return refreshing
  }

  http.interceptors.request.use((config) => {
    const token = options.getAccessToken()
    if (token) config.headers.set('Authorization', `Bearer ${token}`)
    // Der Server wählt danach die Sprache seiner Meldungen.
    config.headers.set('Accept-Language', locale.value)
    return config
  })

  http.interceptors.response.use(
    (response) => response,
    async (error: AxiosError) => {
      const config = error.config as RetriableConfig | undefined
      if (error.response?.status !== 401 || !config || config._retried || config._skipAuthRefresh) {
        throw error
      }
      if (isAuthEndpoint(config.url)) {
        throw error
      }

      config._retried = true
      const auth = await refresh()
      if (!auth) {
        options.onSessionExpired()
        throw error
      }

      config.headers.set('Authorization', `Bearer ${auth.accessToken}`)
      return http.request(config)
    },
  )

  return { http, refresh }
}

function isAuthEndpoint(url: string | undefined): boolean {
  return !!url && /\/api\/auth\/(login|register|refresh|logout)/.test(url)
}

/** Liest die ProblemDetails aus einem Axios-Fehler. */
export function toApiProblem(error: unknown): ApiProblem {
  if (axios.isAxiosError(error)) {
    const data = error.response?.data as ApiProblem | undefined
    if (data && typeof data === 'object') {
      return { ...data, status: data.status ?? error.response?.status }
    }
    if (!error.response) {
      return { title: t('offline') }
    }
    return { status: error.response.status, title: t('failed') }
  }
  return { title: t('unexpected') }
}
