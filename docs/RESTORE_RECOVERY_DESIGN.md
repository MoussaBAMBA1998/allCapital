# Restauration : conception de reprise, non activée

## Statut et politique approuvée

La restauration n'est pas implémentée ; aucune commande ni interface n'est exposée. Le
`RestorePreflightService` expérimental vérifie une archive puis crée et revérifie une copie de
sécurité, mais il ne maintient pas le verrou global et son résultat ne vaut jamais autorisation
pour une restauration ultérieure. Il ne remplace pas les données métier.

La politique audit est désormais fixée : **les événements enregistrés après la sauvegarde
sélectionnée doivent être conservés dans un journal de récupération distinct, consultable par
l'Administrateur ; ils ne sont pas fusionnés artificiellement dans l'audit historique de la
base restaurée.** Un prototype isolé de journal chiffré existe, mais la protection persistante de sa clé, son intégration et son interface ne sont pas implémentées. Voir `RESTORE_IMPLEMENTATION_PROGRESS.md`.
La copie de sécurité chiffrée reste en plus indispensable pour préserver l'état métier récent.

## Architecture de référence

- [Architecture technique et diagramme de transitions](RESTORE_ARCHITECTURE_V1.md) : constat du
  code, invariants, verrou interprocessus, générations scellées et copies de travail, migration,
  validation, sélecteur unique, reprise au démarrage, authentification et limites Windows.
- [Modèle et sécurité du journal de récupération](RECOVERY_AUDIT_JOURNAL.md) : capture intégrale
  de l'audit courant, provenance incertaine des archives V1, schéma, cryptographie, vérification,
  anti-doublons, conservation, sauvegardes et consultation Administrateur séparée.
- [Matrice de défaillance et de reprise](RESTORE_FAILURE_MATRIX.md) : états possibles, détection,
  données à conserver, décision automatique ou maintenance et intervention.
- [Plan d'implémentation et de qualification](RESTORE_QUALIFICATION_PLAN.md) : étapes, résultats
  existants, tests à créer, processus séparés, essais Windows 11 et risques de mise en service.

## Règles non négociables

1. Démarrer en maintenance si l'état, le journal, le verrou ou la sélection sont ambigus ; aucune
   base vide créée pour remplacer une base indisponible. Reprise avant `Database.Initialize`.
2. Valider intégralement la source et une copie de sécurité complète ; capturer et vérifier
   l'audit courant dans le journal distinct avant toute bascule. Préserver aussi les générations
   et la sauvegarde, pas seulement les traces d'événements.
3. Le sélecteur et la décision de bascule sont dans une transaction de contrôle unique ; une
   génération scellée est immuable mais son espace de travail actif doit rester modifiable pour
   les opérations normales. Ne pas confondre leurs garanties.
4. Révoquer les sessions, puis authentifier contre les comptes de la génération sélectionnée.
   Conserver l'identité du demandeur avec sa provenance sans inventer une identité restaurée.
5. Ne pas assimiler `File.Move`, `Flush(true)`, une exception simulée ou un test Linux à une
   preuve de durabilité après coupure sur Windows. La perte simultanée de tous supports ou un
   retour cohérent du journal sans ancrage plus récent n'est pas décelable localement.

Le document d'architecture est suffisamment précis pour cadrer les travaux d'ingénierie, mais
les risques, les preuves de durabilité et certains détails d'implémentation doivent encore être
fermés par les étapes et tests bloquants indiqués. Aucun de ces documents ne certifie un système
opérationnel ou ne modifie le paquet Windows accepté.
