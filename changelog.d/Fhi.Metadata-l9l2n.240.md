category: Fixed
- **A code block in catalogue text no longer hides what follows it.** Where a block opened with three backticks or tildes
  was never closed, only its opening line was drawn. «Les mer» did the same to a correct text when it cut inside a code
  block. All the text is now drawn. With `CatalogueFormatting` on, a long description with a list that ended in an
  opening line alone also threw while it was drawn. (Fhi.Metadata-l9l2n.240)
