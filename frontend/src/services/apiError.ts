/** Machine-readable codes the backend attaches to error responses. */
export const ApiErrorCode = {
  /** No Spotify Connect device is available to receive the command. */
  NoActiveDevice: "NO_ACTIVE_DEVICE",
  /** Spotify is rate limiting us. */
  RateLimited: "RATE_LIMITED",
} as const;

/** The error body returned by the backend. */
interface ApiErrorBody {
  error?: string;
  code?: string;
}

/**
 * An error carrying the HTTP status and the backend's machine-readable code, so callers
 * can tell "no device is listening" from "the token is dead" from "slow down".
 */
export class ApiError extends Error {
  /** The HTTP status code. */
  readonly status: number;

  /** The backend's error code, when it supplied one. */
  readonly code: string | null;

  /** Seconds to wait before retrying, from the Retry-After header. */
  readonly retryAfterSeconds: number | null;

  constructor(
    status: number,
    message: string,
    code: string | null = null,
    retryAfterSeconds: number | null = null,
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
    this.retryAfterSeconds = retryAfterSeconds;
  }

  /** Whether Spotify has no active device to send commands to. */
  get isNoActiveDevice(): boolean {
    return this.code === ApiErrorCode.NoActiveDevice;
  }

  /** Whether we are being rate limited. */
  get isRateLimited(): boolean {
    return this.status === 429;
  }

  /** Whether the backend could not reach Spotify. Transient — retry, do not log out. */
  get isUnavailable(): boolean {
    return this.status === 503;
  }
}

/**
 * Builds an {@link ApiError} from a failed response, reading the backend's error body and
 * the Retry-After header.
 *
 * @param response — the failed response.
 * @param fallbackMessage — used when the body carries no message.
 */
export async function toApiError(
  response: Response,
  fallbackMessage: string,
): Promise<ApiError> {
  let body: ApiErrorBody | null = null;
  try {
    body = (await response.json()) as ApiErrorBody;
  } catch {
    // A non-JSON body is not itself worth reporting.
  }

  const retryAfterHeader = response.headers.get("Retry-After");
  const retryAfterSeconds = retryAfterHeader
    ? Number.parseInt(retryAfterHeader, 10)
    : Number.NaN;

  return new ApiError(
    response.status,
    body?.error ?? fallbackMessage,
    body?.code ?? null,
    Number.isFinite(retryAfterSeconds) ? retryAfterSeconds : null,
  );
}
