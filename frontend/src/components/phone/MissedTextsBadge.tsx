import { MessageCircle } from "lucide-react";
import { usePhone } from "../../hooks/usePhone";
import { badgeCount } from "../../utils/missedTexts";

/** Props for the MissedTextsBadge component. */
interface MissedTextsBadgeProps {
  onOpen: () => void;
}

/**
 * A red pill with the number of texts still unread on the phone. Absent when there are
 * none. Tapping it opens the list.
 */
export function MissedTextsBadge({ onOpen }: MissedTextsBadgeProps) {
  const { missed } = usePhone();
  if (missed.length === 0) return null;

  const label = `${missed.length} missed ${missed.length === 1 ? "text" : "texts"}`;

  return (
    <button
      onClick={onOpen}
      className="flex h-11 items-center gap-1.5 rounded-full bg-red-500 pl-3 pr-3.5 text-white shadow-lg shadow-red-900/40 active:scale-95 focus:outline-none focus:ring-2 focus:ring-white/70"
      aria-label={label}
    >
      <MessageCircle className="h-5 w-5" fill="currentColor" aria-hidden />
      <span className="text-lg font-semibold tabular-nums">{badgeCount(missed.length)}</span>
    </button>
  );
}
