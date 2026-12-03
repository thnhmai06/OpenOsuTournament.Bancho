# The `api.` host HTTP API

The HTTP API of the `api.<domain>` host is documented in one place: the API reference that Basil serves with Scalar.
It is generated from the server's code, so it always matches the running version.

* On a running server: `https://api.<domain>/docs/api/`
* Without a server: [Basil API documentation](https://thnhmai06.github.io/osuBasil/docs/api/)

The reference opens with what every route shares: signing in, the response envelope, error codes, how values are
written, paging and live streams. Each route then lists its parameters, its body, its answer and every error it can
give, with an example for each error code.

Other guides on the same site:

* [`getting-started.md`](../osu-stable/getting-started.md): connecting an osu! client to Basil
* [`irc-client.md`](../irc-client.md): connecting an IRC client
* [`basil-bot.md`](../basil-bot.md): BasilBot chat commands
