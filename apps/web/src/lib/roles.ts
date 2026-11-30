import { t, type MessageKey } from '@/i18n'

/** Der Name einer Gruppenrolle in der gewählten Sprache. Unbekannte Rollen erscheinen unverändert. */
export function roleName(role: string): string {
  return ['Admin', 'Moderator', 'Member'].includes(role) ? t(`role.${role}` as MessageKey) : role
}
