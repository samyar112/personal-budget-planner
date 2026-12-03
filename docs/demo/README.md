# Demo data

`plaid-demo-user.json` is a Plaid Sandbox custom user: six months of fictional history across
checking, savings, a credit card (limit $5,000) and a 401(k). It fills every dashboard card and scores
about 84/100 Healthy.

## Load it

1. In the app, disconnect any sandbox bank already linked. Linking does not replace it.
2. Link a bank and choose **First Platypus Bank**. OAuth banks (Chase, Capital One) ignore custom
   users and silently return Plaid's default data, which has no income.
3. Username `user_custom`, password: the whole JSON. On macOS:
   `pbcopy < docs/demo/plaid-demo-user.json`, then paste.
4. Select all four accounts.

`roll_dates_forward` moves the dates so the newest one lands on the day you link.
