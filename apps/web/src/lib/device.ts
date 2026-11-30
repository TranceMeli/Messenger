import { t } from '@/i18n'

const STORAGE_KEY = 'weeoo.deviceIdentifier'

/**
 * Nicht geheime Kennung dieses Browsers. Sie sorgt dafür, dass ein erneuter Login im selben Browser
 * dasselbe Gerät wiederverwendet statt jedes Mal ein neues anzulegen. Sie ist kein Zugangsdatum.
 */
export function getDeviceIdentifier(): string {
  let id = localStorage.getItem(STORAGE_KEY)
  if (!id) {
    id = crypto.randomUUID()
    localStorage.setItem(STORAGE_KEY, id)
  }
  return id
}

/** Lesbarer Gerätename für die Geräteübersicht, z. B. „Firefox auf Windows“. */
export function getDeviceName(userAgent: string = navigator.userAgent): string {
  const browser = /Edg\//.test(userAgent)
    ? 'Edge'
    : /Firefox\//.test(userAgent)
      ? 'Firefox'
      : /Chrome\//.test(userAgent)
        ? 'Chrome'
        : /Safari\//.test(userAgent)
          ? 'Safari'
          : 'Browser'
  const os = /Windows/.test(userAgent)
    ? 'Windows'
    : /Android/.test(userAgent)
      ? 'Android'
      : /iPhone|iPad/.test(userAgent)
        ? 'iOS'
        : /Mac OS X/.test(userAgent)
          ? 'macOS'
          : /Linux/.test(userAgent)
            ? 'Linux'
            : ''
  return os ? t('device.on', { browser, os }) : browser
}
