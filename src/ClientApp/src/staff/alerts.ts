let context: AudioContext | null = null;

/** Browsers only allow sound after a user gesture: call this from the first click/tap. */
export function unlockAudio(): void {
  try {
    if (!context) {
      const Ctor = window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
      if (Ctor) context = new Ctor();
    }
    if (context && context.state === 'suspended') void context.resume();
  } catch {
    // no audio support: alerts stay visual
  }
}

/** A short two-tone chime (no audio file needed). */
export function playChime(): void {
  try {
    if (!context || context.state !== 'running') return;
    const start = context.currentTime;
    [880, 1175].forEach((frequency, index) => {
      const oscillator = context!.createOscillator();
      const gain = context!.createGain();
      oscillator.type = 'sine';
      oscillator.frequency.value = frequency;
      gain.gain.setValueAtTime(0.0001, start + index * 0.18);
      gain.gain.exponentialRampToValueAtTime(0.25, start + index * 0.18 + 0.02);
      gain.gain.exponentialRampToValueAtTime(0.0001, start + index * 0.18 + 0.16);
      oscillator.connect(gain).connect(context!.destination);
      oscillator.start(start + index * 0.18);
      oscillator.stop(start + index * 0.18 + 0.17);
    });
    if (typeof navigator !== 'undefined' && 'vibrate' in navigator) navigator.vibrate?.(150);
  } catch {
    // ignore
  }
}
