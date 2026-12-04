import { useAppSelector, type RootState } from '@ncodegroup/identity-store';

/** The cells of a console that names none; one frozen value, so the selector returns the same value each time. */
const NO_CELLS: readonly string[] = Object.freeze([]);

/**
 * Reads the cells `ManagementConsole:Cells` names from the runtime configuration: the `cells` the host's bootstrap
 * document publishes for a BFF runtime, and an empty list for any other runtime or when the host names none.
 */
export function selectConfiguredCells(state: RootState): readonly string[] {
  const runtime = state.config.runtime;
  return runtime?.kind === 'bff' ? (runtime.cells ?? NO_CELLS) : NO_CELLS;
}

/** The cells this console is configured to reach; empty when the runtime names none. */
export function useConfiguredCells(): readonly string[] {
  return useAppSelector(selectConfiguredCells);
}

/** Shows a flag of a cell the way a cell table does: `Yes` or `No`. */
export function yesNo(value: boolean): string {
  return value ? 'Yes' : 'No';
}
