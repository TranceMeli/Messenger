/**
 * Die Texte der Web-App. Jeder Bereich liegt in `messages/<bereich>.ts` mit deutscher und englischer Fassung.
 * Neue Texte gehören nie fest in Vorlagen oder Skripte, sondern hierher (`t('bereich.name')`).
 */
import { createTranslator } from '@weeoo/i18n'
import { auth } from './messages/auth'
import { chatList } from './messages/chatList'
import { chatPane } from './messages/chatPane'
import { chatStore } from './messages/chatStore'
import { common } from './messages/common'
import { lib } from './messages/lib'
import { message } from './messages/message'
import { settings } from './messages/settings'
import { account } from './messages/account'
import { groups } from './messages/groups'
import { groupDetail } from './messages/groupDetail'
import { matching } from './messages/matching'
import { accountFlow } from './messages/accountFlow'
// <import>

const de = {
  ...common.de,
  ...auth.de,
  ...lib.de,
  ...chatStore.de,
  ...chatList.de,
  ...message.de,
  ...chatPane.de,
  ...settings.de,
  ...account.de,
  ...groups.de,
  ...groupDetail.de,
  ...matching.de,
  ...accountFlow.de,
  // <de>
}
const en = {
  ...common.en,
  ...auth.en,
  ...lib.en,
  ...chatStore.en,
  ...chatList.en,
  ...message.en,
  ...chatPane.en,
  ...settings.en,
  ...account.en,
  ...groups.en,
  ...groupDetail.en,
  ...matching.en,
  ...accountFlow.en,
  // <en>
}

export type MessageKey = keyof typeof de

/** Alle Texte je Sprache, für Tests und Werkzeuge. */
export const messages = { de, en }

/** Der Text zum Schlüssel in der gewählten Sprache. `t.plural` wählt die Mehrzahlform. */
export const t = createTranslator<MessageKey>({ de, en })
