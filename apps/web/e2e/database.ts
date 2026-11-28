import pg from 'pg'

/**
 * Die Datenbank der E2E-Läufe (ADR-008). Jeder Lauf legt eine frische PostgreSQL-Datenbank an, damit Tests unabhängig
 * vom lokalen Stand sind, und löscht sie danach. Die Zugangsdaten kommen aus TEST_POSTGRES, wie bei den Backend-Tests:
 * "Host=localhost;Port=5432;Username=postgres;Password=…" ohne Datenbankname.
 */
function parse(connection: string) {
  const parts = Object.fromEntries(
    connection
      .split(';')
      .filter((p) => p.includes('='))
      .map((p) => {
        const i = p.indexOf('=')
        return [p.slice(0, i).trim().toLowerCase(), p.slice(i + 1).trim()]
      }),
  )
  return {
    host: parts.host ?? 'localhost',
    port: Number(parts.port ?? 5432),
    user: parts.username ?? parts.user ?? 'postgres',
    password: parts.password ?? '',
  }
}

export function serverConnection(): string {
  const value = process.env.TEST_POSTGRES
  if (!value)
    throw new Error(
      'Die E2E-Tests brauchen PostgreSQL. Setze TEST_POSTGRES (z. B. "Host=localhost;Port=5432;Username=postgres;Password=…", ohne Datenbankname) und öffne ein neues Terminal.',
    )
  return value
}

async function admin<T>(run: (client: pg.Client) => Promise<T>): Promise<T> {
  const client = new pg.Client({ ...parse(serverConnection()), database: 'postgres' })
  await client.connect()
  try {
    return await run(client)
  } finally {
    await client.end()
  }
}

/** Legt eine leere Datenbank an. Die API migriert sie beim Start. */
export async function createDatabase(name: string) {
  await admin(async (c) => {
    await c.query(`DROP DATABASE IF EXISTS "${name}" WITH (FORCE)`)
    await c.query(`CREATE DATABASE "${name}"`)
  })
}

export async function dropDatabase(name: string) {
  await admin((c) => c.query(`DROP DATABASE IF EXISTS "${name}" WITH (FORCE)`))
}
