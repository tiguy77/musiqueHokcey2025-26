# DJ Arena Sync — mêmes comptes Web et Windows

Le site officiel https://arena-dj-20.replit.app fournit les comptes. Le bouton DJ Arena Sync sous Windows utilise le courriel et le mot de passe du même compte, sans code ni jeton manuel. Le mot de passe n'est pas enregistré. L'option Rester connecté conserve uniquement le jeton de session, chiffré par Windows DPAPI. Une session mémorisée permet l'accès aux fichiers téléchargés hors ligne et la synchronisation au démarrage, si activée. La déconnexion revient à la bibliothèque locale et conserve les fichiers du compte dans son profil séparé. Les téléchargements sont séparés par identifiant de compte; ils ne constituent pas un coffre chiffré contre un utilisateur ayant accès au même profil Windows. Les profils locaux et les réglages locaux préexistants restent disponibles en mode local.

## API
- POST /api/desktop/login avec {email,password} ; retourne {token,user:{id,email,displayName}}, id UUID stable de l'utilisateur web, 401 si mauvais identifiants. Aucun code, aucune redirection.
- POST /api/desktop/logout avec Authorization: Bearer pour révoquer la session.
- GET /api/desktop/library avec Authorization: Bearer ; {tracks:[{id,title,category,fileName,sizeBytes,sha256}]}.
- GET /api/desktop/tracks/{id}/download avec Authorization: Bearer ; 200 ou 206 et Content-Range exact. Vérifier l'appartenance au compte sur le serveur à chaque requête.
- Catégories : all, entracte, finGame, PPLocal, PPvis, buts, warmup.
- HTTPS uniquement sur le domaine officiel, aucune redirection. Les jetons sont opaques, révocables et ne sont pas affichés à l'utilisateur.

## À valider avant publication
Compiler Windows et tester deux comptes, inscription web et connexion Windows, séparation des bibliothèques et changement de compte, déconnexion en ligne et hors ligne, révocation, expiration de session, téléchargement, reprise et empreinte SHA-256, lecture hors ligne. Les playlists web arbitraires, les pochettes/BPM et la remontée des fichiers importés localement vers le web ne sont pas encore intégrées.
