/* Access token ve kullanıcı oturumunu sekme ömrü boyunca sessionStorage'da tutar. */
import type { AuthUser } from '../types/api';

interface Session {
  token: string;
  user: AuthUser;
  expiresAt: string | null;
}

const STORAGE_KEY = 'sds.session';
const listeners = new Set<() => void>();

function readStoredSession(): Session | null {
  try {
    const stored = sessionStorage.getItem(STORAGE_KEY);
    return stored ? (JSON.parse(stored) as Session) : null;
  } catch {
    return null;
  }
}

let session = readStoredSession();

function save(next: Session | null) {
  session = next;
  if (next) sessionStorage.setItem(STORAGE_KEY, JSON.stringify(next));
  else sessionStorage.removeItem(STORAGE_KEY);
}

function activeSession(): Session | null {
  if (session?.expiresAt && Date.parse(session.expiresAt) <= Date.now()) save(null);
  return session;
}

function notify() {
  listeners.forEach(listener => listener());
}

export const authStore = {
  getToken: () => activeSession()?.token ?? null,
  getUser: () => activeSession()?.user ?? null,
  setSession: (token: string, user: AuthUser, expiresAt: string | null = null) => {
    save({ token, user, expiresAt });
    notify();
  },
  setUser: (user: AuthUser) => {
    if (!session) return;
    save({ ...session, user });
    notify();
  },
  clear: () => {
    save(null);
    notify();
  },
  subscribe: (listener: () => void) => {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  },
};
