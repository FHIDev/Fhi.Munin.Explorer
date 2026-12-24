category: Fixed
- **A link by code that cannot be looked up right now says so and can be tried again.** Before, a failure was read as «not
  found»: a variable's link became a search for its code, and a kilde's or datasamling's link said that it does not
  exist. Now the address stands, with a sentence and a button that tries the link again. After too many requests the
  button waits until the API lets it in. A code that is not found is handled as before. A shared list's link is
  not changed by this. (Fhi.Metadata-l9l2n.258)
