/** Props for the LoadingSpinner component. */
interface LoadingSpinnerProps {
  /** Optional message to display below the spinner. */
  message?: string;
}

/**
 * A centered loading spinner with an optional message.
 */
export function LoadingSpinner({ message }: LoadingSpinnerProps) {
  return (
    <div className="flex min-h-screen items-center justify-center bg-gray-900">
      <div className="text-center">
        <div className="mx-auto mb-4 h-12 w-12 animate-spin rounded-full border-4 border-gray-600 border-t-spotify-green" />
        {message && <p className="text-gray-400">{message}</p>}
      </div>
    </div>
  );
}
