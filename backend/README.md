# Backend

## Web Push configuration

Generate a VAPID key pair with:

```powershell
npx web-push generate-vapid-keys
```

Set `Push:Vapid:Subject`, `Push:Vapid:PublicKey`, and `Push:Vapid:PrivateKey` in
configuration. Environment variables can override these settings with
`Push__Vapid__Subject`, `Push__Vapid__PublicKey`, and
`Push__Vapid__PrivateKey`. Keep the private key secret and do not commit it.
When the keys are empty, notification delivery is skipped and the public-key
endpoint returns `503 Service Unavailable`.
