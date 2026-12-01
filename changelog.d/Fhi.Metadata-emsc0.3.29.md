category: Fixed
- **One failed load of `explorer-interop.js` no longer switches the module off for the component's life.** A failed
  fetch is reported the same way as a 404 or a Content-Security-Policy refusal, and `KildeSearch`, `VariableSearch` and
  the other components that keep the module took the first one as the host's answer for good: no page title, no kept
  filter fold, no half-ticks, no scroll keeping and no closing of menus on a press outside them, until the component was
  built again. The module is now asked for again on a later render and is not asked for after the third refusal, as
  the saved list's watches already were; a browser that fetches a module again after a failed `import()` of the same
  URL then loads it. `KildeSearch`, `VariableSearch` and the detail pages ask once a render for
  everything they use the module for, so a fetch failing for a render costs each of them one refusal; the browser list
  asks once a read, but its first failed read sets off a render that reads again, so that costs it two. Imports in
  flight together count as one. A host that serves no module is asked for it until the
  third refusal by each of them rather than once (overlapping asks count as one refusal, so that can be more than three
  requests); a host that serves it is asked as before. (Fhi.Metadata-emsc0.3.29)
