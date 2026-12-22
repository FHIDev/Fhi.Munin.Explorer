category: Fixed
- **Work that ends in a code picker tab the reader has left no longer changes what the shown tab says.** A search that
  failed, or an untick, or a tick or «Velg treffene» refused at the limit of 200 choices, emptied the shown tab's hit
  count when it ended after the reader changed tab. An untick that ended there without an error also cleared the shown
  tab's error message. Now only an error of its own is told, in the alert. (Fhi.Metadata-l9l2n.239)
