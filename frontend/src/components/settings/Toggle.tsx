/** Props for the Toggle component. */
interface ToggleProps {
  checked: boolean;
  onChange: (checked: boolean) => void;
  /** What it turns on and off, for screen readers. */
  label: string;
  disabled?: boolean;
}

/** A finger-sized on/off switch in the theme's accent. */
export function Toggle({ checked, onChange, label, disabled }: ToggleProps) {
  return (
    <button
      role="switch"
      aria-checked={checked}
      aria-label={label}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className={`relative h-8 w-14 shrink-0 rounded-full transition-colors focus:outline-none focus:ring-2 focus:ring-accent disabled:opacity-40 ${
        checked ? "bg-accent" : "bg-white/15"
      }`}
    >
      <span
        className={`absolute left-1 top-1 h-6 w-6 rounded-full bg-white shadow transition-transform ${
          checked ? "translate-x-6" : ""
        }`}
      />
    </button>
  );
}
