# Documents — état du candidat de test

Les tables v1 `documents` et `document_types` sont réutilisées, sans migration ; les
associations reposent sur leurs clés étrangères et l'unique association obligatoire.
Le service limite les pièces à 20 Mio et exige un rôle quotidien. Les imports, noms et
extensions sont contrôlés ; PDFium et Skia décodent les formats, l'aperçu affiche des
pixels PNG en mémoire sans ouvrir l'original ni lancer un visualiseur externe. Le rendu
PDF désactive formulaires et annotations. Le statut « remis », sa date facultative et
l'observation sont modifiables ; création et modification sont auditées dans SQLite.

Les fichiers résident sous le dossier privé de données, `documents/<UUID>.dat`. Le dossier
reçoit une ACL Windows protégée pour l'utilisateur du processus et SYSTEM ; les systèmes
Unix de test reçoivent le mode 0700. Le stockage utilise un verrou, un fichier temporaire
unique, Flush, renommage sans écrasement, insertion et audit transactionnels ; après échec
ou interruption, une réconciliation sous verrou retire seulement les noms internes non
référencés. Les documents référencés manquants ou dont la taille/empreinte SHA-256 ne
correspond pas sont refusés et l'enregistrement reste visible. Le chemin d'origine n'est
pas conservé. Le processus doit pouvoir écrire dans son répertoire privé.

## Limites et validation restantes

- Les tests ont été exécutés sous Linux, pas sous Windows. ACL NTFS, rendu PDFium natif,
  démarrage réel du paquet, fenêtres, navigation clavier, DPI et reprise après arrêt forcé
  sont à vérifier sur Windows 11 avant d'appeler le module complet ou de l'utiliser en réel.
- L'ACL sépare les comptes Windows, pas les personnes partageant un même compte Windows :
  quelqu'un ayant accès au profil Windows du processus peut lire les fichiers hors de
  l'application. Les pièces ne sont pas chiffrées au repos. Utiliser un compte Windows
  personnel protégé et limiter l'accès au poste.
- Le rendu natif PDFium/Skia s'exécute dans le processus de l'application, pas dans une
  sandbox isolée. La désactivation des actions/annotations et le décodage raster ne sont
  pas une garantie contre toutes les vulnérabilités des parseurs de fichiers non fiables.
  Le module ne doit pas être utilisé avec des documents sensibles ou non fiables avant
  validation de sécurité adaptée. Limiter les sources et maintenir les dépendances à jour.
- Le validateur examine les tailles des pages et rend la première page des PDF à l'import ;
  une corruption propre à une page ultérieure peut n'être découverte qu'à l'aperçu.
- La réconciliation a des tests automatisés sur fichiers orphelins simulés, mais aucune
  simulation de panne électrique réelle n'a été réalisée sur NTFS ; la persistance après
  panne matérielle ne peut pas être garantie par compilation.
- Aucun flux de sauvegarde/restauration n'est ajouté ; le prototype expérimental demeure
  déconnecté et refuse les bases avec des documents. Aucune sauvegarde applicative complète
  n'est disponible. Ne pas utiliser de données réelles dans cette version de test.
- Dépendances : PDFtoImage 5.4.0 (MIT), PDFium et SkiaSharp via NuGet. Le rendu du candidat
  doit être vérifié avec les bibliothèques Windows natives effectivement empaquetées.
