category: Fixed
- **A list deleted in another tab is taken out of the page, which says so.** Choosing such a list, renaming, deleting,
  copying or emptying it, or removing a variable from it, showed an empty page or said that the list could not be changed
  now, and the list stayed in the picker. The page now says that the list no longer exists, reads the lists again and
  shows the next one, also one made in the other tab. A keyboard user whose focus went with the list is put on
  «Flere valg», or on «Legg til ny liste» when no list is left; after a question in the menu («Slett listen»,
  «Tøm listen») it is «Flere valg» either way. A save button in the search looked as if it had been pressed for nothing;
  it now says that the list no longer exists, and the next press saves to another list, also one made in the other tab.
  For a host that calls `VariableListState` itself: a save to a list Munin no longer has takes that list out of `Lists`
  and raises `Changed`, and the lists are read again before the next save. (Fhi.Metadata-l9l2n.257)
- **«Lagre disse variablene» no longer says «Lagret» for another list.** The button is offered again when the reader changes
  list or takes one of the variables out of it. (Fhi.Metadata-l9l2n.257)
- **A shared list that is saved halfway can be saved again.** When the list was made and its variables then failed, the
  next press was refused because the name was taken. The page now names the list that was made, and the next press with the
  same name adds the rest to it, also after a visit to the search tab. When Munin refused the variables themselves, the
  page says that trying again does not help. A reader who has gone on to another list meanwhile is told by name that the
  new list is not complete. (Fhi.Metadata-l9l2n.257)
- **A list that was made without an answer is used by the next press.** When the connection broke or timed out while a
  reader's first list was made with «Lagre» or «Lagre disse variablene», or a list was made with «Opprett liste», the next
  press made a second list with the same name. (Fhi.Metadata-l9l2n.257)
