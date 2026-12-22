category: Fixed
- **The code picker no longer saves a code the reader has just unticked.** Unticking a code under a parent chosen whole
  first reads that parent's codes. When the reader pressed «Lagre» before the read had ended and the untick was then
  refused, because the read failed, a level was too long, the parent had left the list or the choices would pass 200,
  the picker saved the old choices, and its message was gone. Now nothing is saved, the picker stays open and the
  message stays, also when a tick pressed meanwhile goes through. A tick or «Velg treffene» pressed before «Lagre» and
  refused at 200 stops the save in the same way. (Fhi.Metadata-l9l2n.242)
