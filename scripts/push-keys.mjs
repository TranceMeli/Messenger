// Erzeugt die VAPID-Schlüssel für Web Push (ADR-007, Schritt 7) und legt sie als Benutzergeheimnis der API ab.
// Der private Schlüssel wird nie ausgegeben und liegt nie in einer Datei des Repositorys. Angezeigt wird nur der öffentliche.
//
//   npm run push:keys            legt Schlüssel an, wenn noch keine da sind
//   npm run push:keys -- --force ersetzt vorhandene (alle Abonnements werden dadurch ungültig, Browser müssen neu einschalten)
import { generateKeyPairSync } from 'node:crypto'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

/** Ein neues P-256-Schlüsselpaar im Format von VAPID (base64url, öffentlich 65 Byte, privat 32 Byte). */
export function generateVapidKeys() {
  const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' })
  const pub = publicKey.export({ format: 'jwk' })
  const priv = privateKey.export({ format: 'jwk' })
  const b64 = (value) => Buffer.from(value, 'base64url')
  const uncompressed = Buffer.concat([Buffer.from([0x04]), b64(pub.x), b64(pub.y)])
  return { publicKey: uncompressed.toString('base64url'), privateKey: priv.d }
}

const project = fileURLToPath(new URL('../backend/Messenger.Api', import.meta.url))

function secrets(...args) {
  return spawnSync('dotnet', ['user-secrets', ...args, '--project', project], { encoding: 'utf8' })
}

function main() {
  const force = process.argv.includes('--force')
  const existing = secrets('list')
  if (existing.status !== 0) {
    console.error(
      'Die Benutzergeheimnisse der API ließen sich nicht lesen:\n' +
        (existing.stderr || existing.stdout),
    )
    process.exit(1)
  }
  if (/^Push:PublicKey\s*=/m.test(existing.stdout) && !force) {
    console.log(
      'Es gibt schon Push-Schlüssel. Mit "npm run push:keys -- --force" werden sie ersetzt.',
    )
    return
  }

  const keys = generateVapidKeys()
  for (const [name, value] of [
    ['Push:PublicKey', keys.publicKey],
    ['Push:PrivateKey', keys.privateKey],
  ]) {
    const result = secrets('set', name, value)
    if (result.status !== 0) {
      console.error(`${name} ließ sich nicht speichern:\n` + (result.stderr || result.stdout))
      process.exit(1)
    }
  }
  console.log(
    'Push-Schlüssel angelegt (Benutzergeheimnis der API). Öffentlicher Schlüssel:\n' +
      keys.publicKey,
  )
  console.log('Starte die API neu, damit sie die Schlüssel liest.')
}

// Nur ausführen, wenn direkt gestartet. Die E2E-Konfiguration importiert nur die Funktion.
if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) main()
