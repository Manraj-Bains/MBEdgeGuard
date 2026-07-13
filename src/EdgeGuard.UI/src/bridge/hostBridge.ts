import type { AppSettings, HostEnvelope, SessionLogEntry, Snapshot } from '../protocol/schema';
import { HostEnvelopeSchema, SnapshotSchema } from '../protocol/schema';
import { acceptSequence } from '../protocol/sequence';

declare global {
  interface Window {
    chrome?: {
      webview?: {
        addEventListener: (
          type: 'message',
          listener: (event: MessageEvent) => void,
        ) => void;
        removeEventListener: (
          type: 'message',
          listener: (event: MessageEvent) => void,
        ) => void;
        postMessage: (message: unknown) => void;
      };
    };
  }
}

export type HostListener = (envelope: HostEnvelope, snapshot: Snapshot | null) => void;
export type SessionListener = (entry: SessionLogEntry) => void;

export class HostBridge {
  private lastSequence: number | null = null;
  private lastDecision: string | null = null;
  private readonly onMessage: (event: MessageEvent) => void;

  constructor(
    private readonly onEnvelope: HostListener,
    private readonly onSession: SessionListener,
  ) {
    this.onMessage = (event: MessageEvent) => {
      this.handleRaw(event.data);
    };
  }

  start(): void {
    window.chrome?.webview?.addEventListener('message', this.onMessage);
  }

  stop(): void {
    window.chrome?.webview?.removeEventListener('message', this.onMessage);
  }

  postSettings(settings: AppSettings): void {
    window.chrome?.webview?.postMessage({
      type: 'settings',
      beginnerMode: settings.beginnerMode,
      staleThresholdMs: settings.staleThresholdMs,
      selectedInstrument: settings.selectedInstrument,
      showTechnicalDetails: settings.showTechnicalDetails,
    });
  }

  /** Exposed for tests and browser-only demos. */
  handleRaw(data: unknown): void {
    let parsed: unknown = data;
    if (typeof data === 'string') {
      try {
        parsed = JSON.parse(data);
      } catch {
        this.pushSession('malformed', 'Host message was not valid JSON.');
        return;
      }
    }

    const envelopeResult = HostEnvelopeSchema.safeParse(parsed);
    if (!envelopeResult.success) {
      this.pushSession('malformed', 'Host envelope failed validation.');
      return;
    }

    const envelope = envelopeResult.data;
    let snapshot: Snapshot | null = null;

    if (envelope.kind === 'snapshot' && envelope.payload) {
      const snapResult = SnapshotSchema.safeParse(envelope.payload);
      if (!snapResult.success) {
        this.pushSession('malformed', 'Snapshot payload failed validation.');
        return;
      }

      const seqCheck = acceptSequence(this.lastSequence, snapResult.data.sequence);
      if (!seqCheck.accepted) {
        return;
      }

      this.lastSequence = snapResult.data.sequence;
      snapshot = snapResult.data;

      if (this.lastDecision !== snapshot.decision.state) {
        this.lastDecision = snapshot.decision.state;
        this.pushSession(
          'decision',
          `Decision state changed to ${snapshot.decision.state.toUpperCase()}.`,
        );
      }
    }

    if (envelope.kind === 'session' && envelope.payload && typeof envelope.payload === 'object') {
      const payload = envelope.payload as { type?: string; message?: string };
      if (payload.type && payload.message) {
        this.pushSession(payload.type, payload.message);
      }
    }

    if (envelope.effectiveConnectionState === 'offline') {
      this.lastSequence = null;
    }

    this.onEnvelope(envelope, snapshot);
  }

  private pushSession(type: string, message: string): void {
    this.onSession({
      id: `${Date.now()}-${Math.random().toString(16).slice(2)}`,
      at: new Date().toISOString(),
      type,
      message,
    });
  }
}
