import { describe, expect, it } from 'vitest'
import {
  BIO_MAX_LENGTH,
  DISPLAY_NAME_MAX_LENGTH,
  bio,
  displayName,
  email,
  language,
  password,
  registerSchema,
  timeZone,
  validate,
} from './index'

describe('email', () => {
  it('accepts normal addresses', () => {
    expect(email('melanie@example.de')).toBeNull()
  })

  it.each(['', '   ', 'ohne-at', 'a@b', 'a b@c.de'])('rejects %j', (value) => {
    expect(email(value)).not.toBeNull()
  })
})

describe('password', () => {
  it('accepts a strong password', () => {
    expect(password('Sup3rGeheim-Passwort')).toBeNull()
  })

  it.each([
    ['', 'Passwort ein'],
    ['Kurz1a', 'mindestens 10'],
    ['nurkleinbuchstaben1', 'Großbuchstaben'],
    ['NURGROSSBUCHSTABEN1', 'Kleinbuchstaben'],
    ['KeineZiffernHierX', 'Ziffer'],
  ])('rejects %j', (value, hint) => {
    expect(password(value)).toContain(hint)
  })
})

describe('profile fields', () => {
  it('limits the display name', () => {
    expect(displayName('x'.repeat(DISPLAY_NAME_MAX_LENGTH))).toBeNull()
    expect(displayName('x'.repeat(DISPLAY_NAME_MAX_LENGTH + 1))).not.toBeNull()
    expect(displayName('   ')).not.toBeNull()
  })

  it('limits the bio', () => {
    expect(bio('x'.repeat(BIO_MAX_LENGTH))).toBeNull()
    expect(bio('x'.repeat(BIO_MAX_LENGTH + 1))).not.toBeNull()
  })

  it('checks language codes', () => {
    expect(language('de')).toBeNull()
    expect(language('en-GB')).toBeNull()
    expect(language('deutsch')).not.toBeNull()
  })

  it('checks time zones', () => {
    expect(timeZone('Europe/Berlin')).toBeNull()
    expect(timeZone('Mars/Olympus')).not.toBeNull()
  })
})

describe('validate', () => {
  it('returns errors only for invalid fields', () => {
    const errors = validate(
      { displayName: 'Mel', email: 'kaputt', password: 'Sup3rGeheim-Passwort' },
      registerSchema,
    )
    expect(Object.keys(errors)).toEqual(['email'])
  })

  it('returns an empty object for valid input', () => {
    const errors = validate(
      { displayName: 'Mel', email: 'a@b.de', password: 'Sup3rGeheim-Passwort' },
      registerSchema,
    )
    expect(errors).toEqual({})
  })
})
