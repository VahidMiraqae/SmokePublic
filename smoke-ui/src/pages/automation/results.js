// The backend's words for the outcome of a run or a step, as shown. A run without one is still going.
const LABELS = { Success: 'Succeeded', Failure: 'Failed' }
export const resultLabel = (result) => (result ? LABELS[result] ?? result : 'Running')
