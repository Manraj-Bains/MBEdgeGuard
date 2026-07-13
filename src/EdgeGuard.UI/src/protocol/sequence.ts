export function acceptSequence(
  lastSequence: number | null,
  nextSequence: number,
): { accepted: boolean; reason?: 'duplicate' | 'out_of_order' } {
  if (lastSequence === null) {
    return { accepted: true };
  }
  if (nextSequence === lastSequence) {
    return { accepted: false, reason: 'duplicate' };
  }
  if (nextSequence < lastSequence) {
    return { accepted: false, reason: 'out_of_order' };
  }
  return { accepted: true };
}
