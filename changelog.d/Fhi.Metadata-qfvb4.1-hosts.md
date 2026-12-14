category: Notes for hosts
- **New class `munin-explorer-list-note`, the speech bubble after a saved list row's name.** It sits inside the name's
  span after a no-break space, so it stays with the name's last word, and wraps an inline svg sized 1em in
  `currentColor`. It is `aria-hidden` with a `title`; its words follow the name as `screenreader-only` text. Undrawn it
  shows in the header's colour; Stiler should give it grey60, as the sample stylesheets do, and needs no margin.
