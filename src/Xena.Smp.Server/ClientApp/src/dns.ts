import { ref } from 'vue'
import { call, type DnsCheck } from './api'
import { attempt } from './ui'

export function describeDns(check: DnsCheck): string {
  switch (check.state) {
    case 'resolved':
      return `The DNS names the SMP ${check.smpUrl}`
    case 'notRegistered':
      return `The DNS does not know the participant (${check.dnsName})`
    default:
      return `The DNS did not answer: ${check.error}`
  }
}

/** What the DNS says about participants, by their IDs. */
export function useDnsCheck() {
  const results = ref(new Map<string, DnsCheck>())
  const isChecking = ref(false)
  return {
    results,
    isChecking,
    check: async (ids: string[]) => {
      isChecking.value = true
      await attempt(async () => {
        const answer = ids.length === 0 ? [] : await call<DnsCheck[]>('POST', '/dns-check', undefined, { serviceGroupIds: ids })
        results.value = new Map([...results.value, ...answer.map((c) => [c.serviceGroupId, c] as const)])
      })
      isChecking.value = false
    },
  }
}
