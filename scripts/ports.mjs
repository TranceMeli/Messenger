import net from 'node:net'

/** Prüft, ob ein Port auf der angegebenen Adresse frei ist. Fehler außer „belegt“ (z. B. IPv6 nicht vorhanden) zählen als frei. */
function isFree(port, host) {
  return new Promise((resolve) => {
    const server = net.createServer()
    server.once('error', (error) => resolve(error.code !== 'EADDRINUSE' && error.code !== 'EACCES'))
    server.once('listening', () => server.close(() => resolve(true)))
    server.listen(port, host)
  })
}

/**
 * Gibt den ersten freien Port ab `start` zurück. Geprüft wird auf IPv4 und IPv6, weil „localhost“ je nach
 * Programm auf einer von beiden Adressen landet. Bereits vergebene Ports (`taken`) werden übersprungen,
 * damit zwei Aufrufe hintereinander nicht denselben Port melden.
 */
export async function findFreePort(start, taken = []) {
  for (let port = start; port < start + 100; port++) {
    if (taken.includes(port)) continue
    if ((await isFree(port, '127.0.0.1')) && (await isFree(port, '::1'))) return port
  }
  throw new Error(`Kein freier Port zwischen ${start} und ${start + 99} gefunden.`)
}
