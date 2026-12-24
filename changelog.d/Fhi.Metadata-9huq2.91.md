category: Fixed
- **The token provider's documentation says how long the handler is shared: for as long as the host runs, not a couple
  of minutes.** Anything a token provider captures when it is made is therefore shared between readers until the host
  restarts, so resolve the current reader inside `GetTokenAsync`. The README also says that a Blazor circuit can outlive
  the access token, names the production address, both ways to register and `MuninExplorer:AccessLinks`, and no longer
  says that Stiler lacks rules it has.
