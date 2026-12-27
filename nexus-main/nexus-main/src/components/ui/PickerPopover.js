"use client";

import { useLayoutEffect } from "react";
import { createPortal } from "react-dom";
import { cn } from "@/lib/cn";

const GAP = 8; // from the field, and from the edges of the window

/**
 * The calendar panel of a date or month field. It is drawn in document.body at the field's place, so a dialog or any
 * other scrolling box around the field cannot cut it off. It opens below the field, or above when there is more room
 * there, and always stays inside the window. Focus moves into it, and back to the field when it closes.
 */
export function PickerPopover({ anchorRef, popoverRef, label, className, children }) {
  useLayoutEffect(() => {
    const anchor = anchorRef.current;
    const panel = popoverRef.current;
    if (!anchor || !panel) return undefined;

    const place = () => {
      const a = anchor.getBoundingClientRect();
      const { offsetWidth: w, offsetHeight: h } = panel;
      const below = a.bottom + GAP;
      const above = a.top - GAP - h;
      const top = below + h <= window.innerHeight - GAP || above < GAP ? below : above;
      panel.style.top = `${Math.max(GAP, Math.min(top, window.innerHeight - GAP - h))}px`;
      panel.style.left = `${Math.max(GAP, Math.min(a.left, window.innerWidth - GAP - w))}px`;
    };

    place();
    panel.focus({ preventScroll: true });
    // A month can have more rows than the last one.
    const resized = new ResizeObserver(place);
    resized.observe(panel);
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    return () => {
      resized.disconnect();
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
      if (panel.contains(document.activeElement)) anchor.focus({ preventScroll: true });
    };
  }, [anchorRef, popoverRef]);

  return createPortal(
    <div
      ref={popoverRef}
      role="dialog"
      aria-label={label}
      tabIndex={-1}
      className={cn(
        "motion-pop fixed z-[70] rounded-xl border border-[#d5e3df] bg-cream p-3 shadow-xl outline-none dark:border-nexus-700 dark:bg-nexus-900",
        className
      )}
    >
      {children}
    </div>,
    document.body
  );
}
