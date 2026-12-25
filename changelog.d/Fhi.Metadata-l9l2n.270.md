category: Fixed
- **A shared list that could not be opened can be tried again from the message that says so.** Before, a signed-in reader
  whose link failed lost the code from the address and had to find the link once more. Now a button looks the same code up
  again, signed in and signed out, and the code is in the address again when the list opens. After too many requests the
  button waits until the API lets it in. A code that does not exist gets no such button. A list that
  opens after the reader has gone to another tab no longer moves them back or puts its code in the address. (Fhi.Metadata-l9l2n.270)
