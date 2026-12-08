import type { ReactNode } from "react";

export type IconName =
  | "sparkles" | "car" | "wrench" | "wifi" | "bolt" | "leaf" | "store" | "shield" | "lock"
  | "userPlus" | "user" | "mail" | "inbox" | "search" | "calendar" | "home" | "truck" | "utensils" | "camera";

const paths: Record<IconName, ReactNode> = {
  sparkles: (
    <>
      <path d="M12 3l1.8 4.7L18.5 9.5l-4.7 1.8L12 16l-1.8-4.7L5.5 9.5l4.7-1.8L12 3Z" />
      <path d="M19 15l.8 2.2L22 18l-2.2.8L19 21l-.8-2.2L16 18l2.2-.8L19 15Z" />
      <path d="M5 16l.6 1.6L7.2 18l-1.6.6L5 20.2l-.6-1.6L2.8 18l1.6-.4L5 16Z" />
    </>
  ),
  car: (
    <>
      <path d="M3 13l1.8-5.2A2.5 2.5 0 0 1 7.2 6h9.6a2.5 2.5 0 0 1 2.4 1.8L21 13v4.5a1 1 0 0 1-1 1h-1.5a1 1 0 0 1-1-1V16H6.5v1.5a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V13Z" />
      <path d="M3 13h18" />
      <circle cx="7" cy="14.6" r="0.9" fill="currentColor" stroke="none" />
      <circle cx="17" cy="14.6" r="0.9" fill="currentColor" stroke="none" />
    </>
  ),
  wrench: <path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76Z" />,
  wifi: (
    <>
      <path d="M2.5 9.5a14 14 0 0 1 19 0" />
      <path d="M5.5 13a9.5 9.5 0 0 1 13 0" />
      <path d="M8.5 16.3a5 5 0 0 1 7 0" />
      <circle cx="12" cy="19.3" r="1.1" fill="currentColor" stroke="none" />
    </>
  ),
  bolt: <path d="M13 2 4.5 13.5H11L10 22l9-12h-6.5L13 2Z" />,
  leaf: (
    <>
      <path d="M5 19C5 10 10 5 20 4c0 10-5 15-13 15H5Z" />
      <path d="M5 19c3-5 6-8 10-10" />
    </>
  ),
  store: (
    <>
      <path d="M4 9.5 5.5 4h13L20 9.5" />
      <path d="M4 9.5a2.7 2.7 0 0 0 5.3 0 2.7 2.7 0 0 0 5.4 0 2.7 2.7 0 0 0 5.3 0" />
      <path d="M5 12v8h14v-8" />
      <path d="M10 20v-5h4v5" />
    </>
  ),
  shield: (
    <>
      <path d="M12 3l7.5 2.8v5.7c0 4.5-3 8-7.5 9.5-4.5-1.5-7.5-5-7.5-9.5V5.8L12 3Z" />
      <path d="m8.8 12 2.3 2.3 4.3-4.6" />
    </>
  ),
  lock: (
    <>
      <rect x="4.5" y="10.5" width="15" height="10" rx="2" />
      <path d="M8 10.5V7.5a4 4 0 0 1 8 0v3" />
      <circle cx="12" cy="15.5" r="1.2" fill="currentColor" stroke="none" />
    </>
  ),
  userPlus: (
    <>
      <circle cx="10" cy="8" r="3.5" />
      <path d="M3.5 20a6.5 6.5 0 0 1 13 0" />
      <path d="M19 8v6M16 11h6" />
    </>
  ),
  user: (
    <>
      <circle cx="12" cy="8" r="3.5" />
      <path d="M5 20a7 7 0 0 1 14 0" />
    </>
  ),
  mail: (
    <>
      <rect x="3" y="5.5" width="18" height="13" rx="2" />
      <path d="m3.5 7 8.5 6 8.5-6" />
    </>
  ),
  inbox: (
    <>
      <path d="M4 13 6.5 5h11L20 13v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1v-5Z" />
      <path d="M4 13h4.5l1 2.5h5l1-2.5H20" />
    </>
  ),
  search: (
    <>
      <circle cx="11" cy="11" r="6" />
      <path d="m20 20-4.2-4.2" />
    </>
  ),
  calendar: (
    <>
      <rect x="4" y="5.5" width="16" height="14.5" rx="2" />
      <path d="M4 10h16M8.5 3.5v4M15.5 3.5v4" />
    </>
  ),
  home: (
    <>
      <path d="m3.5 11 8.5-7 8.5 7" />
      <path d="M5.5 9.8V20h13V9.8" />
      <path d="M10 20v-5.5h4V20" />
    </>
  ),
  truck: (
    <>
      <path d="M2.5 6.5h11v10h-11z" />
      <path d="M13.5 10h4.2l3.3 3.3v3.2h-7.5" />
      <circle cx="7" cy="17.5" r="1.8" />
      <circle cx="17" cy="17.5" r="1.8" />
    </>
  ),
  utensils: (
    <>
      <path d="M7 3v18" />
      <path d="M4 3v5a3 3 0 0 0 6 0V3" />
      <path d="M17 21v-7" />
      <path d="M17 14c-1.7 0-3-1.6-3-5 0-3.3 1.3-6 3-6v11Z" />
    </>
  ),
  camera: (
    <>
      <path d="M3 8.5h4l1.6-2.5h6.8L17 8.5h4V19H3V8.5Z" />
      <circle cx="12" cy="13.5" r="3.5" />
    </>
  ),
};

/** A line icon. Decorative by default: pair it with visible text, never use it alone as a label. */
export function Icon({ name, size = 24, className = "" }: { name: IconName; size?: number; className?: string }) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      width={size}
      height={size}
      fill="none"
      stroke="currentColor"
      strokeWidth="1.7"
      strokeLinecap="round"
      strokeLinejoin="round"
      className={className}
    >
      {paths[name]}
    </svg>
  );
}

export type Tone = "teal" | "sky" | "amber" | "violet" | "rose";

// Written out in full so the stylesheet contains every class.
const toneClasses: Record<Tone, string> = {
  teal: "bg-accent-teal-surface text-accent-teal",
  sky: "bg-accent-sky-surface text-accent-sky",
  amber: "bg-accent-amber-surface text-accent-amber",
  violet: "bg-accent-violet-surface text-accent-violet",
  rose: "bg-accent-rose-surface text-accent-rose",
};

export const tones: Tone[] = ["teal", "sky", "amber", "violet", "rose"];

/** A coloured tile holding an icon. `motion` picks how the icon moves. */
export function IconTile({
  name,
  tone = "teal",
  size = "md",
  motion = "none",
  delayMs,
  className = "",
}: {
  name: IconName;
  tone?: Tone;
  size?: "sm" | "md" | "lg";
  /**
   * float: gentle continuous movement (use sparingly). pop: appears once with a small bounce.
   * hover: moves when the surrounding `group` is hovered or focused.
   */
  motion?: "none" | "float" | "hover" | "pop";
  /** Offsets the idle movement so a group of tiles does not move in step. */
  delayMs?: number;
  className?: string;
}) {
  const box = size === "lg" ? "size-14 rounded-2xl" : size === "sm" ? "size-9 rounded-lg" : "size-11 rounded-xl";
  const iconSize = size === "lg" ? 30 : size === "sm" ? 18 : 24;
  const hoverMotion = name === "car" ? "group-hover:animate-drive group-focus-within:animate-drive" : "group-hover:animate-wiggle group-focus-within:animate-wiggle";
  const iconMotion = motion === "hover" ? hoverMotion : name === "bolt" && motion === "float" ? "animate-glow" : "";
  return (
    <span aria-hidden="true" style={delayMs ? { animationDelay: `${delayMs}ms` } : undefined} className={`grid shrink-0 place-items-center ${box} ${toneClasses[tone]} ${motion === "float" ? "animate-float" : motion === "pop" ? "animate-pop-in" : ""} ${className}`.trim()}>
      <Icon name={name} size={iconSize} className={iconMotion} />
    </span>
  );
}
