# DJ Arena Sync — Windows / Web

Le client Windows démarre en mode local, même sans Internet. Le bouton DJ Arena Sync permet de saisir l'adresse HTTPS du site et le jeton individuel généré dans le compte web. Le jeton peut être mémorisé de façon chiffrée pour l'utilisateur Windows et la synchronisation au démarrage est facultative. Déconnecter ne supprime pas les MP3 locaux; la révocation du jeton se fait sur le site.

## Contrat d'API attendu du site
- HTTPS, sans redirection. Toutes les requêtes portent Authorization: Bearer <jeton>.
- GET /api/desktop/library : objet JSON avec un tableau tracks, chacun contenant id (UUID), title, category, fileName (MP3), sizeBytes (entier positif), sha256 (64 caractères hexadécimaux du fichier original).
- Catégories : all, entracte, finGame, PPLocal, PPvis, buts, warmup.
- GET /api/desktop/tracks/{id}/download : octets originaux, réponse 200 ou 206 avec Content-Range exact pour une reprise. Chaque requête doit vérifier l'appartenance au compte.
- 401/403 pour les jetons invalides/révoqués ou accès non autorisé.

Les fichiers sont rangés dans la bibliothèque importée de l'application, sous LocalAppData/ArenaDJ/musiques. Les fichiers sont validés par taille et SHA-256 avant d'être rendus visibles; une reprise utilise le fichier partiel. Aucun fichier MP3 local existant n'est écrasé ou supprimé. Le même contenu n'est téléchargé qu'une fois par catégorie; les anciennes musiques intégrées à l'installateur restent séparées. Le client conserve les titres personnalisés locaux.

## Portée actuelle
Synchronisation des MP3 et des catégories de jeu, titre, progression et reprise. Les playlists personnalisées web, BPM, artistes, pochettes, dossier configurable et analyse audio ne sont pas encore intégrés au client; la synchronisation automatique est limitée au démarrage. Les fichiers téléchargés restent accessibles à l'utilisateur Windows local après déconnexion, conformément au mode hors ligne. Les anciennes classes cloud PostgreSQL ne sont plus utilisées au démarrage.

## Validation avant publication
1. Compiler le client Windows et vérifier l'installation.
2. Créer deux comptes web et tester qu'aucun ne peut accéder aux morceaux privés de l'autre, même via un ID direct.
3. Ajouter un MP3 dans chacune des catégories; vérifier lecture et titres locaux sans Internet après synchronisation.
4. Synchroniser deux fois, vérifier l'absence de doublons par catégorie et la préservation des MP3 locaux.
5. Interrompre un transfert puis le reprendre; vérifier SHA-256, et qu'un fichier partiel n'est jamais visible comme MP3.
6. Révoquer le jeton et vérifier les refus, démarrage local, absence de secrets en clair dans les réglages.
7. Tester synchronisation au démarrage, déconnexion et lecture existante.
