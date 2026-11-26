// Startet API und Web-App für die Entwicklung und nimmt jeweils den nächsten freien Port.
// Die Standardports sind 5272 (API) und 5173 (Web). Ist einer belegt, wird der nächste freie gewählt,
// und die Web-App bekommt die API-Adresse automatisch über den Vite-Proxy mit.
import { spawn } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { findFreePort } from './ports.mjs'

const root = fileURLToPath(new URL('..', import.meta.url))
const apiPort = await findFreePort(Number(process.env.API_PORT ?? 5272))
const webPort = await findFreePort(Number(process.env.WEB_PORT ?? 5173), [apiPort])

console.log(`\nAPI: http://localhost:${apiPort}`)
console.log(`Web: http://localhost:${webPort}   <- im Browser öffnen\n`)

const children = [
  spawn(
    'dotnet',
    [
      'run',
      '--project',
      'backend/Messenger.Api',
      '--no-launch-profile',
      '--urls',
      `http://localhost:${apiPort}`,
    ],
    { cwd: root, stdio: 'inherit', env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development' } },
  ),
  spawn(`npm run dev -w @weeoo/web -- --port ${webPort}`, {
    cwd: root,
    stdio: 'inherit',
    shell: true,
    env: { ...process.env, VITE_API_PROXY_TARGET: `http://localhost:${apiPort}` },
  }),
]

// Endet einer der beiden, beenden wir auch den anderen, damit kein Prozess auf einem Port zurückbleibt.
let stopping = false
function stop(code = 0) {
  if (stopping) return
  stopping = true
  for (const child of children) child.kill()
  process.exitCode = code
}
for (const child of children) child.on('exit', (code) => stop(code ?? 0))
process.on('SIGINT', () => stop())
process.on('SIGTERM', () => stop())
