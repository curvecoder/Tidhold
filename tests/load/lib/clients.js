// Addresses the load generator gives its simulated clients in X-Forwarded-For. They are private test addresses, never
// contacted: each block of scenarios gets its own second octet so that the server's limits per address see distinct people.
// Plain JavaScript without k6 imports, so that the Node chat client shares it.
const firstOctet = 10

/** The address of simulated client number `id` in block `block` (one block per kind of client). */
export function clientAddress(block, id) {
  return [firstOctet, block, Math.floor(id / 250) % 250, (id % 250) + 1].join('.')
}

/** Blocks of addresses, one per kind of simulated client. */
export const blocks = { browsing: 77, actions: 78, chat: 79 }
