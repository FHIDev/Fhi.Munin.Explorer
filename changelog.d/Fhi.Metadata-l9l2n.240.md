category: Fixed
- **Catalogue text in a code block that is never closed is drawn, not lost.** Only the line that opens the block, with
  three backticks or tildes, was drawn. «Les mer» did the same to a correct text when it cut inside a code block. With
  `CatalogueFormatting` on, a description with a list could also throw while it was drawn, when the text ended in such an
  opening line. (Fhi.Metadata-l9l2n.240)
