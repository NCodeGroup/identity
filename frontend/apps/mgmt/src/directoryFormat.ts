/**
 * How the console shows what the global directory reports: its times in the browser's locale and the issuers a tenant
 * gave up. The cell page and the directory page format them the same way.
 *
 * This module is UI-free so the formatting is unit-tested.
 */

/** Shows a time the directory reports in the browser's locale. */
export function localTime(when: string): string {
  return new Date(when).toLocaleString();
}

/** Shows the issuers a tenant gave up as a comma-separated list, or a dash when it gave up none. */
export function issuerList(issuers: readonly string[]): string {
  return issuers.length === 0 ? '—' : issuers.join(', ');
}
