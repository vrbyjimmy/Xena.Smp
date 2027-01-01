import { computed, shallowRef } from 'vue'
import { get, type IdentifierKind, type IdentifierName } from './api'

// The readable names of identifiers, read once: they change only with files of the server.
const lists = { 'document-types': shallowRef<IdentifierName[]>([]), processes: shallowRef<IdentifierName[]>([]) }
const names = computed(() => new Map([...lists['document-types'].value, ...lists.processes.value].map((n) => [n.id, n])))
let reading: Promise<unknown> | undefined

function read() {
  reading ??= Promise.all((Object.keys(lists) as IdentifierKind[]).map(async (kind) => (lists[kind].value = await get<IdentifierName[]>(`/identifier-names/${kind}`)))).catch(() => {
    // only a help: the page works without, and the next one asks again
    reading = undefined
  })
}

/** The known identifiers, and the name of one: `undefined` for one that is not known. */
export function useIdentifierNames() {
  read()
  return { lists, nameOf: (id: string) => names.value.get(id) }
}

/** After the server has read the files again. */
export function forgetIdentifierNames() {
  reading = undefined
}
