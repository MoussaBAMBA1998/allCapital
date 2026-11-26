# Alliance Capital — UI/UX implementation review

Reference: `/home/user/uploads/ALLIANCE_CAPITAL_DESIGN_SYSTEM.md` (the uploaded design-system document; no separate `design.md` was provided).

## Audit of previous interface
- Login opened a client list directly; there was no persistent application shell, sidebar or dashboard.
- Screens used default WinForms buttons, inputs and data grids, with inconsistent spacing, font choices and hierarchy.
- Modules were opened as separate modal windows from the customer list, with no clear selected navigation item or page context.
- Payment entry showed summary behind the modal rather than inside the entry form.
- Empty lists, row selection and status display lacked consistent presentation. Editors and confirmations had inconsistent sizing and styles.
- No logo asset was supplied; no reminder, document or backup UI is currently implemented.

## Changes in this iteration
- Added a WinForms main shell with navy sidebar, line icons, active indicator, header, page context and sign-out.
- Added a dashboard view backed by existing application services: real clients, available motorcycles, active/paid contracts and remaining amount. No invented reminder data.
- Embedded existing customer, stock, contracts, approval and expense screens without replacing their event handlers and services; payment remains accessible from contracts.
- Centralized color and typography tokens and styling of shared buttons, fields, table headers, rows, status text and empty-grid messages across existing forms and dialogs.
- Displayed contract, client, price, paid amount and remaining amount in the payment entry dialog. Reopening the customer editor after a failed save preserves entered values.
- Kept database schema and existing financial/permission services unchanged. Dashboard aggregation is isolated in an application service and uses the existing contract status/balance.

## Known gaps and validation status
- No Windows 11 environment was available; no screen, interaction, 100/125/150% DPI or resizing behavior has been visually tested. Cross-compilation is not visual validation. The redesign must not be considered complete until Windows checks pass.
- Official Alliance Capital logo was not supplied, so the shell uses text, not a substitute logo.
- Reminder/follow-up, document and backup screens cannot be redesigned until those business modules are implemented; dashboard explicitly says reminders are unavailable.
- The full design-system treatment (rounded cards/controls, polished custom dialogs and notifications, badge shapes, client/contract detail views, all empty/error states, field-level validation and accessible keyboard/focus audit) remains unfinished. Native Windows message boxes are still used.
- The dashboard deliberately does not invent overdue-client figures; the corresponding existing business service is not available.
- UI behavior and contrast, particularly during sidebar navigation and modal editors, needs hands-on regression testing before trusting the build. Never use real customer or financial data in this test version.

## Windows test checklist
1. At 100%, 125%, and 150% display scaling: start application, resize from 1366x768 down to a smaller supported window; check sidebar, toolbar scrolling, content and dialogs for clipping.
2. Tab/Shift+Tab through sign-in, navigation, forms and dialogs. Check visible focus, Enter behavior, readable labels, grid selection and empty states.
3. Confirm dashboard totals against the sample database; make a payment or cancel an eligible contract and reopen dashboard to confirm refresh.
4. Exercise Standard and Administrator permissions, client and stock create/edit, contract creation and delivery, exact and excessive payments, correction request/rejection/approval, and cancellation return checks.
5. Recheck error and confirmation dialogs, selection styles, contrast and amount alignment. Record screenshots and defects; test-only database can be reset using the supplied reset command.

## Rappels et dépenses — ajout de test
Le menu persistant contient Rappels, avec filtres à traiter/en retard/traités/tous, tableau individuel et confirmation explicite. Le tableau de bord indique le nombre de rappels à traiter. Dépenses permet de créer et de demander une correction ; Demandes affiche les instantanés et la décision. Ces écrans reprennent les composants et couleurs partagés, mais leur fidélité visuelle et leur ergonomie ne sont pas validées sur Windows : contrôler notamment redimensionnement, défilement, clavier et 100/125/150 % DPI. Les boutons/contrôles ne reproduisent pas tous les détails arrondis, icônes, états et illustrations du document de référence ; les boîtes de confirmation Windows standard restent utilisées. Aucun logo officiel fourni. Les valeurs d'une correction de dépense sont présentées en sections textuelles, pas sous forme de panneau comparatif élaboré. Ne pas considérer l'interface comme entièrement conforme au design avant contrôle visuel et corrections.

## Tableau de bord — révision visuelle ciblée

- La marque est affichée en toutes lettres dans l'en-tête de la navigation ; les pictogrammes
  linéaires sont partagés, le menu actif est mis en évidence par un fond contrasté, un accent
  latéral et une graisse plus forte ; le focus clavier est dessiné.
- Les cinq KPI existants sont conservés, avec cartes homogènes, icônes et disposition adaptable.
  Le montant utilise `N0` français et `FCFA` sans ellipse ; la largeur minimale de la carte est
  calculée depuis le texte, et le conteneur défile si l'espace disponible est insuffisant.
- Le bloc de rappels montre les comptes existants et jusqu'à quatre occurrences réelles, avec
  un accès à l'écran Rappels. Les données proviennent toujours des services existants ; aucune
  règle de calcul, autorisation, paiement ou base de données n'a été modifiée.
- Aucun graphique de collecte n'est ajouté : aucune série mensuelle agrégée n'est exposée par
  le service existant. Aucun widget de contrats récents n'a été ajouté pour garder cette
  intervention ciblée et éviter un chargement supplémentaire ; la liste des contrats existe.
- L'image du logo officiel reste absente des fichiers fournis. Les composants sont dessinés à
  partir des couleurs et polices de référence, mais la conformité visuelle complète, le rendu,
  le défilement, le focus, les grands montants et les échelles DPI restent à valider sous
  Windows 11 à 100 %, 125 % et 150 %. Les écrans hors tableau de bord ne sont pas refondus.
