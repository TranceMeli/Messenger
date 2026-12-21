import { area } from '../area'

export const accountFlow = area(
  {
    'title.checkMail': 'Postfach prüfen',
    'title.confirmEmail': 'Adresse bestätigen',
    'title.forgotPassword': 'Passwort vergessen',
    'title.resetPassword': 'Neues Passwort',
    'title.mailbox': 'Lokales Postfach',
    'title.appModeration': 'App-Moderation',
    'nav.moderation': 'Moderation',

    'acct.forgotLink': 'Passwort vergessen?',
    'acct.backToLogin': 'Zur Anmeldung',
    'acct.resend': 'Mail erneut senden',
    'acct.resent': 'Die Mail ist unterwegs.',
    'acct.openMailbox': 'Lokales Postfach öffnen',
    'acct.localHint':
      'WeeOo läuft lokal und hat keinen Mailserver. Alle Mails liegen im lokalen Postfach.',
    'acct.notConfirmedResend': 'Bestätigungsmail erneut senden',

    'check.title': 'Schau in dein Postfach',
    'check.body':
      'Wir haben eine Mail an {email} geschickt. Klicke auf den Link darin, um dein Konto zu bestätigen. Danach kannst du dich anmelden.',

    'confirm.working': 'Deine Adresse wird bestätigt …',
    'confirm.doneTitle': 'Adresse bestätigt',
    'confirm.doneBody': 'Dein Konto ist bereit. Du kannst dich jetzt anmelden.',
    'confirm.failTitle': 'Der Link gilt nicht (mehr)',
    'confirm.failBody':
      'Er ist abgelaufen oder wurde schon benutzt. Gib deine E-Mail-Adresse ein, dann schicken wir einen neuen.',
    'confirm.newLink': 'Neuen Link anfordern',

    'forgot.title': 'Passwort vergessen',
    'forgot.intro':
      'Gib die E-Mail-Adresse deines Kontos ein. Wir schicken dir einen Link, mit dem du ein neues Passwort wählst.',
    'forgot.submit': 'Link senden',
    'forgot.doneTitle': 'Mail unterwegs',
    'forgot.doneBody':
      'Wenn es ein Konto mit dieser Adresse gibt, ist eine Mail mit einem Link unterwegs. Er gilt eine Stunde und nur einmal.',

    'reset.title': 'Neues Passwort wählen',
    'reset.intro': 'Wähle ein neues Passwort für dein Konto.',
    'reset.newPassword': 'Neues Passwort',
    'reset.submit': 'Passwort speichern',
    'reset.doneTitle': 'Passwort geändert',
    'reset.doneBody': 'Du bist auf allen Geräten abgemeldet. Melde dich mit dem neuen Passwort an.',
    'reset.failTitle': 'Der Link gilt nicht (mehr)',
    'reset.failBody': 'Er ist abgelaufen oder wurde schon benutzt. Fordere einen neuen an.',
    'reset.newLink': 'Neuen Link anfordern',

    'mailbox.title': 'Lokales Postfach',
    'mailbox.intro':
      'Es gibt keinen Mailserver. Alle Mails, die WeeOo verschickt, liegen hier. Nur für die Entwicklung.',
    'mailbox.filter': 'Nur Mails an',
    'mailbox.refresh': 'Aktualisieren',
    'mailbox.clear': 'Postfach leeren',
    'mailbox.empty': 'Keine Mails.',
    'mailbox.to': 'An: {to}',
    'mailbox.off':
      'Das lokale Postfach ist ausgeschaltet. Es gehört nur in die Entwicklung (Einstellung Account:LocalMailboxEnabled).',
    'mailbox.kind.ConfirmEmail': 'Bestätigung',
    'mailbox.kind.ResetPassword': 'Passwort zurücksetzen',

    'amod.title': 'App-Moderation',
    'amod.intro':
      'Hier landen Meldungen gegen Admins von Gruppen. Sie kann in der Gruppe niemand entscheiden.',
    'amod.group': 'Gruppe: {name}',
    'amod.empty': 'Keine Meldungen gegen Admins.',
    'amod.denied': 'Diese Seite ist nur für das Moderationsteam.',
    'amod.open': 'Offen ({count})',
    'amod.decided': 'Entschieden ({count})',
  },
  {
    'title.checkMail': 'Check your mailbox',
    'title.confirmEmail': 'Confirm address',
    'title.forgotPassword': 'Forgot password',
    'title.resetPassword': 'New password',
    'title.mailbox': 'Local mailbox',
    'title.appModeration': 'App moderation',
    'nav.moderation': 'Moderation',

    'acct.forgotLink': 'Forgot your password?',
    'acct.backToLogin': 'Back to login',
    'acct.resend': 'Send mail again',
    'acct.resent': 'The mail is on its way.',
    'acct.openMailbox': 'Open local mailbox',
    'acct.localHint':
      'WeeOo runs locally and has no mail server. All mails are in the local mailbox.',
    'acct.notConfirmedResend': 'Send confirmation mail again',

    'check.title': 'Check your mailbox',
    'check.body':
      'We sent a mail to {email}. Click the link in it to confirm your account. After that you can log in.',

    'confirm.working': 'Confirming your address …',
    'confirm.doneTitle': 'Address confirmed',
    'confirm.doneBody': 'Your account is ready. You can log in now.',
    'confirm.failTitle': 'This link is no longer valid',
    'confirm.failBody':
      'It has expired or has already been used. Enter your email address and we will send a new one.',
    'confirm.newLink': 'Request a new link',

    'forgot.title': 'Forgot your password?',
    'forgot.intro':
      'Enter the email address of your account. We will send you a link to choose a new password.',
    'forgot.submit': 'Send link',
    'forgot.doneTitle': 'Mail on its way',
    'forgot.doneBody':
      'If there is an account with this address, a mail with a link is on its way. It is valid for one hour and works once.',

    'reset.title': 'Choose a new password',
    'reset.intro': 'Choose a new password for your account.',
    'reset.newPassword': 'New password',
    'reset.submit': 'Save password',
    'reset.doneTitle': 'Password changed',
    'reset.doneBody': 'You have been logged out on all devices. Log in with the new password.',
    'reset.failTitle': 'This link is no longer valid',
    'reset.failBody': 'It has expired or has already been used. Please request a new one.',
    'reset.newLink': 'Request a new link',

    'mailbox.title': 'Local mailbox',
    'mailbox.intro':
      'There is no mail server. All mails WeeOo sends are stored here. For development only.',
    'mailbox.filter': 'Only mails to',
    'mailbox.refresh': 'Refresh',
    'mailbox.clear': 'Empty mailbox',
    'mailbox.empty': 'No mails.',
    'mailbox.to': 'To: {to}',
    'mailbox.off':
      'The local mailbox is switched off. It belongs to development only (setting Account:LocalMailboxEnabled).',
    'mailbox.kind.ConfirmEmail': 'Confirmation',
    'mailbox.kind.ResetPassword': 'Password reset',

    'amod.title': 'App moderation',
    'amod.intro':
      'Reports against group admins land here. Nobody inside the group can decide them.',
    'amod.group': 'Group: {name}',
    'amod.empty': 'No reports against admins.',
    'amod.denied': 'This page is for the moderation team only.',
    'amod.open': 'Open ({count})',
    'amod.decided': 'Decided ({count})',
  },
)
