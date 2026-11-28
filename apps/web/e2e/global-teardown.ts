import { dropDatabase } from './database'

/** Räumt die Datenbank des Laufs weg. Die Konfiguration hat ihren Namen in E2E_DB_NAME abgelegt. */
export default async function globalTeardown() {
  const name = process.env.E2E_DB_NAME
  if (name) await dropDatabase(name)
}
