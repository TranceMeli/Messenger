import { area } from '../area'

export const chatStore = area(
  {
    'chatStore.gone': 'Diese Unterhaltung ist nicht mehr verfügbar.',
    'chatStore.cannotWrite': 'In dieser Unterhaltung kannst du nicht mehr schreiben.',
    'chatStore.tooFast': 'Du sendest zu schnell. Bitte warte einen Moment.',
    'chatStore.listFailed': 'Die Chats konnten nicht geladen werden.',
    'chatStore.messagesFailed': 'Die Nachrichten konnten nicht geladen werden.',
    'chatStore.olderFailed': 'Ältere Nachrichten konnten nicht geladen werden.',
    'chatStore.newerFailed': 'Neue Nachrichten konnten nicht geladen werden.',
    'chatStore.sendFailed': 'Die Nachricht konnte nicht gesendet werden.',
    'chatStore.fileRejected': 'Die Datei wurde nicht angenommen.',
    'chatStore.cannotSend': 'In dieser Unterhaltung kannst du nichts mehr senden.',
    'chatStore.offline': 'Keine Verbindung.',
  },
  {
    'chatStore.gone': 'This conversation is no longer available.',
    'chatStore.cannotWrite': 'You can no longer write in this conversation.',
    'chatStore.tooFast': 'You are sending too fast. Please wait a moment.',
    'chatStore.listFailed': 'The chats could not be loaded.',
    'chatStore.messagesFailed': 'The messages could not be loaded.',
    'chatStore.olderFailed': 'Older messages could not be loaded.',
    'chatStore.newerFailed': 'New messages could not be loaded.',
    'chatStore.sendFailed': 'The message could not be sent.',
    'chatStore.fileRejected': 'The file was not accepted.',
    'chatStore.cannotSend': 'You can no longer send anything in this conversation.',
    'chatStore.offline': 'No connection.',
  },
)
