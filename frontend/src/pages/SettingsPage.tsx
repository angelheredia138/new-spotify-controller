import { useState } from "react";
import { Link } from "react-router-dom";
import { House, LayoutGrid, Palette, Smartphone, UserRound, type LucideIcon } from "lucide-react";
import { useClearOfDiscordCorner } from "../hooks/useClearOfDiscordCorner";
import { useSettings } from "../context/SettingsContext";
import { DiscordLayer } from "../components/discord/DiscordLayer";
import { ErrorMessage } from "../components/ErrorMessage";
import { ThemeSection } from "../components/settings/ThemeSection";
import { TilesSection } from "../components/settings/TilesSection";
import { ContactsSection } from "../components/settings/ContactsSection";
import { PhoneSection } from "../components/settings/PhoneSection";

type SectionId = "theme" | "tiles" | "contacts" | "phone";

const SECTIONS: { id: SectionId; label: string; icon: LucideIcon }[] = [
  { id: "theme", label: "Theme", icon: Palette },
  { id: "tiles", label: "Tiles", icon: LayoutGrid },
  { id: "contacts", label: "Contacts", icon: UserRound },
  { id: "phone", label: "Phone", icon: Smartphone },
];

/**
 * The settings screen, opened by a long press on the home clock. Sections down the
 * left (below the Discord corner when there's a call), the chosen one on the right.
 */
export function SettingsPage() {
  const [section, setSection] = useState<SectionId>("theme");
  const { error, clearError } = useSettings();
  const { ref: navRef, padding: navPadding } = useClearOfDiscordCorner<HTMLElement>();

  return (
    <div className="relative flex h-screen w-full flex-col overflow-hidden hub-bg">
      <div className="relative z-20 flex h-full flex-col p-6 pt-4">
        <DiscordLayer>{error && <ErrorMessage message={error} onDismiss={clearError} />}</DiscordLayer>

        <header className="mb-4 flex items-center justify-end gap-3">
          <h1 className="text-xl font-semibold text-white">Settings</h1>
          <Link
            to="/"
            className="ml-2 flex items-center gap-2 rounded-full bg-white/10 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-white/20 focus:outline-none focus:ring-2 focus:ring-accent focus:ring-offset-2 focus:ring-offset-black"
            aria-label="Home"
          >
            <House className="h-5 w-5" />
            Home
          </Link>
        </header>

        <div className="flex min-h-0 flex-1 gap-6">
          <nav ref={navRef} className="flex w-44 shrink-0 flex-col gap-2" style={{ paddingTop: navPadding }}>
            {SECTIONS.map(({ id, label, icon: Icon }) => {
              const selected = section === id;
              return (
                <button
                  key={id}
                  onClick={() => setSection(id)}
                  aria-current={selected ? "page" : undefined}
                  className={`flex h-14 items-center gap-3 rounded-xl px-4 text-left font-semibold ring-1 transition-colors focus:outline-none focus:ring-2 focus:ring-accent ${
                    selected ? "bg-accent/15 text-white ring-accent/40" : "text-gray-300 ring-transparent"
                  }`}
                >
                  <Icon className={`h-5 w-5 ${selected ? "text-accent-light" : ""}`} aria-hidden />
                  {label}
                </button>
              );
            })}
          </nav>

          <main className="min-h-0 flex-1 overflow-y-auto pb-2 pr-1">
            {section === "theme" && <ThemeSection />}
            {section === "tiles" && <TilesSection />}
            {section === "contacts" && <ContactsSection />}
            {section === "phone" && <PhoneSection />}
          </main>
        </div>
      </div>
    </div>
  );
}
