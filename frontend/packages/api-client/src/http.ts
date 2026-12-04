import type { ProblemDetails } from './types';

/** Error thrown for any non-2xx response; carries the ProblemDetails body and request id. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;
  readonly requestId: string | null;

  constructor(status: number, problem: ProblemDetails, requestId: string | null) {
    super(problem.title ?? `HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
    this.requestId = requestId;
  }

  get isConflict() {
    return this.status === 409;
  }
  get isValidation() {
    return this.status === 422 || this.status === 400;
  }
  get isForbidden() {
    return this.status === 403;
  }
  get isNotFound() {
    return this.status === 404;
  }
  get isNetwork() {
    return this.status === 0;
  }
}

export function isApiError(e: unknown): e is ApiError {
  return e instanceof ApiError;
}

export interface ApiConfig {
  /** Base URL prefix, '' for same-origin (dev proxy / same host in production). */
  baseUrl: string;
  /** Returns the UI language for Accept-Language. */
  getLanguage: () => string;
  /** Name of the antiforgery cookie and header (ASP.NET Core antiforgery). */
  csrfCookie: string;
  csrfHeader: string;
  /** GET that sets a fresh antiforgery cookie; used to retry a write after `antiforgery_invalid`. */
  antiforgeryPath: string;
}

const config: ApiConfig = {
  baseUrl: (import.meta.env?.VITE_API_BASE_URL as string | undefined) ?? '',
  getLanguage: () => (typeof document !== 'undefined' ? document.documentElement.lang || 'sr-Latn' : 'sr-Latn'),
  csrfCookie: 'XSRF-TOKEN',
  csrfHeader: 'X-XSRF-TOKEN',
  antiforgeryPath: '/api/auth/antiforgery',
};

export function configureApi(partial: Partial<ApiConfig>) {
  Object.assign(config, partial);
}

function readCookie(name: string): string | null {
  if (typeof document === 'undefined') return null;
  const m = document.cookie.match(new RegExp(`(?:^|; )${name.replace(/[-.]/g, '\\$&')}=([^;]*)`));
  return m ? decodeURIComponent(m[1]!) : null;
}

export function newIdempotencyKey(): string {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(16)}-${Math.random().toString(16).slice(2)}`;
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  /** Same key must be reused for retries of the same user action (T17, T28). */
  idempotencyKey?: string;
  signal?: AbortSignal;
  headers?: Record<string, string>;
  query?: Record<string, string | number | undefined | null>;
}

const SAFE = new Set(['GET', 'HEAD', 'OPTIONS']);

interface SendInit {
  method: string;
  headers: Record<string, string>;
  body?: BodyInit;
  signal?: AbortSignal | null;
}

/** Low-level send: cookie auth, antiforgery header, Accept-Language, ProblemDetails → ApiError. */
async function send(url: string, init: SendInit, retried = false): Promise<{ data: unknown; status: number; headers: Headers }> {
  try {
    return await sendOnce(url, init);
  } catch (e) {
    // Antiforgery token rotated/expired (e.g. API restart): fetch a fresh one and retry the write once.
    if (!retried && e instanceof ApiError && e.status === 400 && e.problem.code === 'antiforgery_invalid' && !SAFE.has(init.method)) {
      await sendOnce(config.antiforgeryPath, { method: 'GET', headers: {} });
      return send(url, init, true);
    }
    throw e;
  }
}

async function sendOnce(url: string, init: SendInit): Promise<{ data: unknown; status: number; headers: Headers }> {
  const headers: Record<string, string> = { Accept: 'application/json', 'Accept-Language': config.getLanguage(), ...init.headers };
  if (!SAFE.has(init.method)) {
    const token = readCookie(config.csrfCookie);
    if (token) headers[config.csrfHeader] = token;
  }
  let res: Response;
  try {
    res = await fetch(`${config.baseUrl}${url}`, { method: init.method, headers, body: init.body, credentials: 'include', signal: init.signal ?? undefined });
  } catch (e) {
    if ((e as Error).name === 'AbortError') throw e;
    throw new ApiError(0, { title: 'Network error', detail: (e as Error).message }, null);
  }
  const headerRequestId = res.headers.get('X-Request-Id') ?? res.headers.get('Request-Id');
  if (!res.ok) {
    let problem: ProblemDetails = { status: res.status, title: res.statusText };
    try {
      const text = await res.text();
      if (text) problem = { ...problem, ...(JSON.parse(text) as ProblemDetails) };
    } catch {
      /* non-JSON body */
    }
    throw new ApiError(res.status, problem, problem.requestId ?? problem.traceId ?? headerRequestId);
  }
  if (res.status === 204) return { data: undefined, status: res.status, headers: res.headers };
  const ct = res.headers.get('Content-Type') ?? '';
  return { data: ct.includes('json') ? await res.json() : await res.text(), status: res.status, headers: res.headers };
}

/** Typed JSON request used by the hand-written hooks. */
export async function request<T>(path: string, opts: RequestOptions = {}): Promise<T> {
  const method = opts.method ?? 'GET';
  const headers: Record<string, string> = { ...opts.headers };
  let body: BodyInit | undefined;
  if (opts.body instanceof FormData) body = opts.body;
  else if (opts.body !== undefined) {
    headers['Content-Type'] = 'application/json';
    body = JSON.stringify(opts.body);
  }
  if (opts.idempotencyKey) headers['Idempotency-Key'] = opts.idempotencyKey;
  let url = path;
  if (opts.query) {
    const qs = new URLSearchParams();
    for (const [k, v] of Object.entries(opts.query)) if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    const q = qs.toString();
    if (q) url += `?${q}`;
  }
  return (await send(url, { method, headers, body, signal: opts.signal })).data as T;
}

/**
 * Mutator for orval-generated clients (`override.mutator` in orval.config.ts).
 * Generated functions call `orvalFetch<{ data; status; headers }>(url, init)`; non-2xx throws ApiError
 * so TanStack Query's error state (and our ErrorState/ConflictBanner) handles it.
 */
export async function orvalFetch<T>(url: string, init: RequestInit = {}): Promise<T> {
  const headers: Record<string, string> = {};
  new Headers(init.headers).forEach((v, k) => (headers[k] = v));
  const r = await send(url, { method: (init.method ?? 'GET').toUpperCase(), headers, body: init.body ?? undefined, signal: init.signal });
  return r as T;
}

/** Props for <ErrorState>: request id + backend error code/params (translated in the UI). */
export function errorProps(e: unknown): { requestId: string | null; code?: string; params?: Record<string, string> } {
  return isApiError(e) ? { requestId: e.requestId, code: e.problem.code, params: e.problem.params } : { requestId: null };
}
