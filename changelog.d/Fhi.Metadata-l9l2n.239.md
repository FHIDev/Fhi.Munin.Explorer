category: Fixed
- **Work that ends in a code picker tab the reader has left no longer changes what the shown tab says.** An untick, a tick or
  «Velg treffene» that hit the limit of 200 choices after the reader changed tab emptied the shown tab's hit count, a
  search that failed there could have the count read out again, and an untick that ended there cleared the shown tab's
  error message. Now only an error of its own is told, in the alert. (Fhi.Metadata-l9l2n.239)
