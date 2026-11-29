# DESIGN SYSTEM & UI/UX SPECIFICATION

## Application de gestion commerciale et de suivi des paiements --- Alliance Capital

**Document de référence destiné à la refonte visuelle de l'application
existante**\
**Cible :** Windows Desktop · C# · .NET 10 · WinForms · SQLite\
**Priorité :** qualité visuelle premium, ergonomie irréprochable,
simplicité d'utilisation

------------------------------------------------------------------------

## 1. Objet et périmètre de ce document

L'application est destinée à **Alliance Capital**. Le logo fourni
constitue la référence visuelle officielle pour définir l'identité
graphique de l'application.

La logique métier et les fonctionnalités principales ont déjà été
conçues dans la discussion de développement. Le travail demandé à
présent porte sur leur **présentation visuelle et leur expérience
d'utilisation** : couleurs, typographie, hiérarchie visuelle,
dimensions, espacements, composants, formulaires, tableaux, navigation,
états, retours visuels et animations.

### Instruction fondamentale

Cette intervention est une **refonte UI/UX**, pas une nouvelle
conception fonctionnelle.

-   Conserver les règles métier, calculs, validations, statuts,
    scénarios et comportements déjà validés.
-   Ne pas supprimer, inventer ou modifier une fonctionnalité sans
    demander une validation explicite.
-   Ne pas modifier le schéma de base de données ni les contrats de
    service uniquement pour des raisons esthétiques.
-   Ne pas réécrire la logique métier dans les formulaires.
-   Ne pas transformer l'application en ERP complexe.
-   En cas de conflit entre ce document et une règle métier déjà
    validée, **la règle métier existante prévaut**. Signaler le conflit
    au lieu de prendre une décision silencieuse.

Le résultat doit être une application Windows soignée, cohérente et
crédible, avec une finition visuelle comparable à un logiciel
professionnel commercialisé.

------------------------------------------------------------------------

## 2. Direction artistique

### 2.1. Intention

Créer une interface **sobre, élégante, moderne, rassurante et premium**.

L'application doit exprimer : - la confiance et le sérieux d'une
entreprise financière ; - la stabilité et la maîtrise ; - la clarté des
informations financières ; - la simplicité opérationnelle ; - une
identité de marque reconnaissable, sans reproduire le logo partout.

Le design doit être professionnel, pas décoratif. Il faut éviter
l'apparence d'un vieux logiciel de gestion Windows, mais également
éviter une interface fantaisiste ou excessivement animée.

### 2.2. Lecture du logo

Le logo Alliance Capital fourni présente trois éléments visuels
dominants :

1.  **Bleu marine profond** pour le fond et l'identité principale.
2.  **Rouge vif** pour l'accent du symbole.
3.  **Blanc légèrement bleuté** pour le symbole et la typographie.

Palette extraite visuellement du fichier fourni (les valeurs peuvent
varier légèrement selon l'anti-crénelage du logo) :

  Rôle           Couleur       Code
  -------------- ------------- -----------
  Bleu marque    Bleu marine   `#183962`
  Rouge marque   Rouge         `#DC1421`
  Blanc logo     Blanc froid   `#E9F4FF`

Le bleu marine doit être la couleur structurante de l'interface. Le
rouge doit rester un accent rare et maîtrisé. **Ne pas utiliser le rouge
comme couleur principale de tous les boutons.**

------------------------------------------------------------------------

## 3. Système de couleurs

Adopter une interface claire (light theme) comme thème principal. Elle
est plus confortable pour une utilisation quotidienne prolongée, la
lecture de tableaux et la consultation de montants.

### 3.1. Palette recommandée

  -----------------------------------------------------------------------
  Token                   Code                    Usage
  ----------------------- ----------------------- -----------------------
  `Brand.Navy`            `#183962`               Barre latérale,
                                                  éléments de marque,
                                                  titres forts

  `Brand.NavyDark`        `#102A47`               Variante plus profonde,
                                                  survol de la navigation

  `Brand.NavyLight`       `#EAF0F7`               Fond des éléments
                                                  sélectionnés, badges
                                                  bleus

  `Brand.Red`             `#DC1421`               Accent de marque,
                                                  action destructive avec
                                                  prudence

  `Brand.RedLight`        `#FCEBED`               Fond d'alerte rouge
                                                  très léger

  `Surface.Page`          `#F5F7FA`               Fond général de
                                                  l'application

  `Surface.Card`          `#FFFFFF`               Cartes, formulaires,
                                                  panneaux

  `Surface.Subtle`        `#F0F3F7`               Zones secondaires et
                                                  en-têtes de tableaux

  `Border.Default`        `#E2E8F0`               Bordures discrètes

  `Text.Primary`          `#172B3A`               Texte principal

  `Text.Secondary`        `#617286`               Libellés et
                                                  informations
                                                  secondaires

  `Text.Disabled`         `#98A5B3`               Texte désactivé

  `State.Success`         `#16845B`               Soldé, opération
                                                  réussie

  `State.SuccessLight`    `#E8F5EF`               Fond succès

  `State.Warning`         `#B7791F`               Échéance proche,
                                                  attention

  `State.WarningLight`    `#FFF5DF`               Fond avertissement

  `State.Danger`          `#C83B45`               Retard, erreur, action
                                                  destructive

  `State.DangerLight`     `#FCEBED`               Fond erreur/retard

  `State.Info`            `#3478B8`               Information neutre

  `State.InfoLight`       `#EAF2FA`               Fond information
  -----------------------------------------------------------------------

### Signature orange et surfaces de travail

| Jeton | Couleur | Usage |
|---|---|---|
| Accent.Orange | `#E58A2B` | Repère de navigation, filet de section, connexion et enregistrement du paiement |
| Accent.OrangeDark | `#984C10` | Soulignement de l’onglet actif et contour interactif sur fond clair |
| Accent.OrangeLight | `#FFF1DF` | Ligne sélectionnée, champ en cours de saisie et sélecteur de période |
| Accent.OrangeHover | `#F0A44F` | Survol d’une action signature avec texte marine foncé |
| Surface.WarmWhite | `#FFFCF7` | Titres de section et bandeau de page entre le fond gris et les cartes blanches |

Le marine structure la navigation, l’identité du dossier et le solde contractuel.
Dans la fiche client, la référence précède le nom ; les actions et les coordonnées restent sur des surfaces distinctes.
Le bandeau contextuel des listes rapproche la sélection de ses commandes lorsque la largeur le permet.
Les valeurs en FCFA gardent leur taille naturelle et les blocs financiers reviennent à la ligne.

Les boutons signature portent un texte marine foncé. Les opérations destructives conservent le rouge.
Une sélection peut être orange quelle que soit la situation métier. Le badge de statut porte son propre libellé
et sa couleur fonctionnelle, y compris sur une ligne sélectionnée. Le logo officiel conserve ses couleurs originales.

### 3.2. Règles d'utilisation des couleurs

-   Le bleu marine représente l'identité et la navigation.
-   Le rouge de la marque est un accent, pas un code universel d'erreur.
-   Les couleurs d'état doivent conserver leur sens partout dans
    l'application.
-   Un retard doit être reconnaissable sans dépendre uniquement de la
    couleur : ajouter un libellé explicite et, si possible, une icône.
-   Le vert signifie uniquement une réussite ou un état positif.
-   Le jaune/orange indique une échéance proche ou une vigilance.
-   Le rouge fonctionnel indique une erreur, un retard ou une action
    destructive.
-   Ne pas multiplier les couleurs saturées.
-   Ne pas utiliser de dégradés comme décoration.
-   Vérifier le contraste des textes, boutons et badges.

------------------------------------------------------------------------

## 4. Typographie

### 4.1. Police

Utiliser **Segoe UI** comme police principale, disponible nativement
dans l'environnement Windows.

Ne pas ajouter de police externe sans nécessité démontrée. Éviter les
polices fantaisie, les textes en italique fréquents et les capitales
intégrales.

### 4.2. Échelle typographique

  Élément                     Taille indicative Graisse
  ------------------------- ------------------- ----------
  Titre principal de page                 24 px Semibold
  Titre de section                    17--18 px Semibold
  Titre de carte                      14--16 px Semibold
  Valeur KPI importante               26--30 px Bold
  Texte courant                       13--14 px Regular
  Libellé de champ                    12--13 px Semibold
  Texte secondaire                    11--12 px Regular
  Bouton                              13--14 px Semibold
  Badge/statut                        11--12 px Semibold

Les tailles sont des valeurs de référence à adapter à la mise à
l'échelle Windows. Ne pas réduire le texte pour faire entrer davantage
d'informations : réorganiser l'écran à la place.

### 4.3. Hiérarchie

Chaque écran doit avoir : 1. un titre évident ; 2. une courte
explication ou un contexte si utile ; 3. une action principale
clairement identifiable ; 4. un contenu organisé en sections ; 5. des
informations secondaires visuellement discrètes.

Les montants importants doivent être faciles à repérer, mais ne doivent
pas écraser les autres informations.

------------------------------------------------------------------------

## 5. Grille, espacements et formes

### 5.1. Espacements

Utiliser une échelle cohérente basée sur 4 ou 8 pixels :

-   4 px : rapprochement d'éléments liés ;
-   8 px : espacement compact ;
-   12 px : espacement entre libellé et contrôle ;
-   16 px : espacement standard entre composants ;
-   24 px : séparation entre sections ;
-   32 px : séparation majeure.

Éviter les contrôles collés aux bords et les espaces irréguliers.

### 5.2. Rayons et bordures

-   Cartes : rayon visuel de 10 à 12 px.
-   Champs et boutons : rayon de 6 à 8 px.
-   Badges : forme arrondie, hauteur compacte.
-   Bordures : 1 px, gris clair.
-   Ombres : très discrètes, uniquement si elles améliorent la
    séparation des surfaces.

WinForms standard ne fournit pas tous ces rendus nativement. Si
nécessaire, créer des composants personnalisés légers (dessin GDI+),
réutilisables et centralisés. Ne pas multiplier les implémentations
différentes d'un même composant.

### 5.3. Alignement

-   Aligner les titres, cartes et tableaux sur une même grille.
-   Aligner les montants à droite.
-   Aligner les dates de manière uniforme.
-   Garder les libellés et champs cohérents dans tous les formulaires.
-   Prévoir des marges respirantes.
-   Ne pas centrer tous les textes : privilégier l'alignement à gauche
    pour la lecture et à droite pour les nombres.

------------------------------------------------------------------------

## 6. Structure générale de la fenêtre

### 6.1. Fenêtre principale

Concevoir une fenêtre principale avec trois zones :

1.  **Navigation latérale** à gauche.
2.  **Barre supérieure** pour le contexte et les actions globales.
3.  **Zone centrale** pour le contenu de la page.

Disposition indicative pour un écran de bureau courant : - Largeur
initiale recommandée : environ 1366 px. - Hauteur initiale recommandée :
environ 768 px. - Navigation latérale : 220 à 240 px. - Barre supérieure
: 64 à 72 px. - Marges de contenu : 24 à 28 px.

Ces dimensions ne doivent jamais être codées comme des contraintes
rigides. La fenêtre doit rester redimensionnable et s'adapter aux
résolutions plus petites. Tester également la mise à l'échelle Windows à
100 %, 125 % et 150 %.

### 6.2. Navigation latérale

La barre latérale utilise le bleu marine `#183962`.

En haut : - logo Alliance Capital fourni ; - taille suffisante pour être
lisible ; - conserver ses proportions ; - ne pas le déformer, recolorer
ou redessiner ; - prévoir une variante compacte si la navigation est
réduite.

La navigation reprend les écrans disponibles : Tableau de bord, Clients, Motos / Stock,
Contrats, Rappels et Demandes.

Chaque entrée doit contenir une icône simple et un libellé. L'entrée
active doit être immédiatement identifiable par un fond bleu plus clair
ou une surface contrastée, un indicateur latéral orange et un texte
suffisamment contrasté.

Ne pas ajouter des entrées qui ne correspondent pas à une fonctionnalité
existante.

### 6.3. Barre supérieure

Afficher : - le nom de la page ou un fil d'Ariane lorsque cela aide à se
repérer ; - éventuellement la date du jour ; - les actions globales
réellement utiles ; - un accès discret aux paramètres si déjà prévu.

Ne pas inventer un profil utilisateur, une cloche de notification
connectée ou un avatar si l'application ne possède pas ces
fonctionnalités.

### 6.4. Zone de contenu

-   Fond général `#F5F7FA`.
-   Cartes blanches pour les groupes d'informations.
-   Espacement régulier.
-   Une action principale par écran, mise en avant.
-   Les actions secondaires sont visuellement moins fortes.
-   Éviter les panneaux qui se chevauchent et les fenêtres surgissantes
    inutiles.

------------------------------------------------------------------------

## 7. Design du tableau de bord

Le tableau de bord doit répondre à la question : **« Que dois-je faire
et quelle est la situation actuelle ? »**

### 7.1. En-tête

Titre : « Tableau de bord »\
Sous-titre court : « Vue d'ensemble de l'activité ».

### 7.2. Indicateurs

Présenter les indicateurs déjà disponibles dans la logique existante
sous forme de cartes KPI : - Motos disponibles. - Contrats actifs. -
Contrats soldés. - Clients en retard. - Montants restant à encaisser.

Ne pas afficher un chiffre fictif. Les valeurs doivent provenir des
données réelles. Si aucune donnée n'existe, afficher un état vide
explicite.

Chaque carte : - possède un libellé court ; - affiche une valeur lisible
; - peut contenir une icône discrète ; - évite les décorations et
graphiques sans utilité ; - ne doit pas être cliquable si aucune
navigation pertinente n'existe.

### 7.3. Priorité opérationnelle

La zone des rappels doit être visuellement prioritaire. Elle doit
présenter les clients à contacter, les échéances proches et les retards
selon les catégories métier déjà validées.

Le tableau de bord ne doit pas être une simple collection de chiffres :
il doit orienter la secrétaire vers l'action.

Ne pas créer de nouvelles règles de calcul des rappels dans l'interface.

------------------------------------------------------------------------

## 8. Design des listes et tableaux

Les listes de clients, motos, contrats et paiements doivent être
lisibles, denses juste ce qu'il faut, et faciles à parcourir.

### 8.1. Apparence

-   En-tête de tableau sur fond `#F0F3F7`.
-   Lignes blanches.
-   Hauteur de ligne indicative : 44 à 52 px.
-   Séparateurs horizontaux discrets.
-   Survol de ligne léger.
-   Ligne sélectionnée clairement identifiable.
-   Texte principal à gauche.
-   Montants alignés à droite.
-   Dates alignées de manière cohérente.
-   Statuts affichés en badges textuels.

### 8.2. Contrôles au-dessus des listes

Selon les fonctions déjà prévues : - champ de recherche visible ; -
filtres simples et compréhensibles ; - bouton d'ajout principal ; -
nombre de résultats si disponible ; - pagination uniquement si le volume
de données la justifie.

Éviter de mettre tous les filtres avancés en permanence à l'écran. Les
options secondaires peuvent être regroupées dans une zone de filtres
repliable si cela reste simple à utiliser.

### 8.3. Actions par ligne

Privilégier une action principale explicite et un menu d'actions
secondaires. Ne pas afficher cinq ou six petites icônes
incompréhensibles sur chaque ligne.

Les actions destructives doivent être éloignées des actions courantes et
confirmées.

### 8.4. États des listes

Prévoir systématiquement : - chargement ; - liste remplie ; - aucun
résultat de recherche ; - aucune donnée enregistrée ; - erreur de
chargement.

Les états vides doivent expliquer simplement quoi faire ensuite, sans
afficher un écran blanc.

------------------------------------------------------------------------

## 9. Formulaires et saisie

La saisie doit être rapide, guidée et cohérente.

### 9.1. Principes

-   Regrouper les champs par thème.
-   Utiliser des libellés permanents au-dessus des champs, pas
    uniquement des placeholders.
-   Marquer clairement les champs obligatoires.
-   Afficher les formats attendus lorsque cela aide.
-   Préremplir uniquement les données réellement déductibles et déjà
    autorisées par la logique métier.
-   Ne jamais demander à la secrétaire de saisir une valeur que
    l'application calcule automatiquement.
-   Conserver les données saisies si une validation échoue.
-   Placer les messages d'erreur près du champ concerné.
-   Éviter les formulaires interminables : organiser en sections
    lisibles ou étapes seulement si la saisie le justifie réellement.

### 9.2. Champs

-   Hauteur indicative : 38 à 42 px.
-   Bordure claire au repos.
-   Bordure bleue au focus.
-   Fond désactivé distinct mais lisible.
-   Indication d'erreur en rouge, avec un message concret.
-   Taille de texte au moins équivalente au texte courant.

### 9.3. Boutons

**Primaire :** fond bleu marine et texte blanc. La connexion et l’enregistrement du paiement utilisent le fond signature orange et le texte marine foncé.\
**Secondaire :** fond blanc, bordure claire, texte bleu/gris foncé.\
**Destructif :** rouge réservé aux suppressions ou annulations
réellement destructives, avec confirmation.\
**Lien/action discrète :** texte bleu, sans fond lourd.

Les boutons doivent avoir : - un libellé explicite ; - une zone
cliquable confortable ; - un état normal, survolé, pressé et désactivé
; - un retour visuel après clic.

Ne pas utiliser « OK » ou « Valider » lorsque l'action peut être nommée
précisément : préférer « Enregistrer le paiement », « Créer le contrat
», etc.

------------------------------------------------------------------------

## 10. Fiches détaillées

### 10.1. Fiche client

La fiche client doit être structurée en blocs clairement séparés :

1.  Identité et référence.
2.  Coordonnées du client.
3.  Informations du témoin.
4.  Liste des contrats associés.
5.  Historique ou informations pertinentes déjà disponibles.

Les numéros de téléphone doivent être faciles à lire et à copier. Les
informations du témoin doivent être visibles sans devoir ouvrir un autre
module.

### 10.2. Fiche contrat

Présenter en premier : - référence du contrat ; - identité du client ; -
moto concernée ; - prix total ; - total versé ; - reste à payer ; -
durée négociée ; - date effective de remise ; - date limite ; - statut
financier et situation de l'échéance.

Le **reste à payer** doit être très visible, sans être confondu avec le
total versé.

Les paiements associés doivent apparaître dans une section historique
distincte.

### 10.3. Fiche moto

Afficher : - référence ; - marque et modèle ; - numéro de châssis ; -
statut ; - contrat/client associé lorsque cette relation existe déjà.

Le statut doit être compréhensible par un libellé, pas uniquement par
une couleur.

------------------------------------------------------------------------

## 11. Écran Paiements

La saisie d'un paiement doit être particulièrement rassurante, car elle
touche directement aux données financières.

Avant validation, afficher clairement : - le client et le contrat
concernés ; - le prix total ; - le total déjà versé ; - le reste à payer
; - le montant saisi.

Le système doit continuer à appliquer les règles métier existantes :
montant entier en FCFA, refus d'un montant supérieur au solde, recalcul
automatique et conservation de l'historique.

Après enregistrement, présenter une confirmation visuelle contenant le
montant enregistré et le nouveau solde. Ne pas afficher une réussite si
l'enregistrement en base a échoué.

Les paiements annulés doivent être visuellement distingués des paiements
valides, sans les faire disparaître de l'historique.

------------------------------------------------------------------------

## 12. Écran Rappels / Relances

Cet écran est prioritaire dans l'expérience utilisateur.

La secrétaire doit comprendre immédiatement : - qui contacter
aujourd'hui ; - qui approche de son échéance ; - qui est en retard.

### 12.1. Présentation d'une ligne ou carte de rappel

Afficher en priorité : - nom et prénom du client ; - numéro de téléphone
; - marque/modèle de la moto ; - reste à payer ; - date limite ; - motif
du rappel.

L'action « Ouvrir la fiche » doit être facile à trouver. L'action
permettant d'enregistrer une relance doit être évidente si elle existe
dans la logique actuelle.

### 12.2. Hiérarchie visuelle

-   Retard : badge rouge doux et texte « En retard ».
-   Échéance proche : badge orange doux et texte explicite.
-   À contacter aujourd'hui : accent bleu ou ambre selon la règle d'état
    retenue.
-   Contrat soldé : ne pas afficher dans la liste des actions à
    effectuer, conformément à la règle métier.

Ne pas transformer cet écran en système de notifications intrusives. Il
s'agit d'une liste d'actions claire et exploitable.

### 12.3. Historique des relances

Dans la fiche ou l'historique du contrat, présenter les contacts
effectués sous forme chronologique. Distinguer visuellement une relance
réalisée d'un rappel calculé automatiquement.

------------------------------------------------------------------------

## 13. Dialogues, confirmations et retours d'action

Les dialogues doivent être courts, explicites et cohérents.

### Confirmation

Avant une opération sensible, expliquer : - ce qui va se passer ; - sur
quel client, contrat ou paiement ; - si l'action est réversible ou non,
lorsque c'est pertinent.

Éviter les confirmations génériques comme « Êtes-vous sûr ? ».

### Messages de succès

Exemples : - « Client enregistré avec succès. » - « Paiement de 150 000
FCFA enregistré. » - « Sauvegarde terminée. »

### Messages d'erreur

Un message doit expliquer le problème et la manière de le corriger.

Mauvais exemple : « Erreur SQL 19 ».\
Bon exemple : « Ce numéro de châssis existe déjà. Vérifiez la moto
enregistrée. »

Les détails techniques peuvent être conservés dans un journal technique,
mais ne doivent pas être exposés à la secrétaire.

### Notifications temporaires

Utiliser des messages discrets pour les confirmations non bloquantes. Ne
pas faire disparaître automatiquement une erreur importante avant que
l'utilisateur ait pu la lire.

------------------------------------------------------------------------

## 14. Animations et micro-interactions

Le rendu doit être vivant mais discret.

### Animations autorisées si elles sont faciles à maintenir

-   transition douce de sélection dans la navigation ;
-   léger changement de fond au survol des boutons et lignes ;
-   apparition discrète d'un message de succès ;
-   ouverture/fermeture fluide d'une zone secondaire, si cela améliore
    réellement la compréhension.

### Limites

-   Durée indicative : 120 à 180 ms pour une micro-interaction.
-   Pas d'animation longue au démarrage.
-   Pas de compteurs qui défilent inutilement.
-   Pas de parallaxe, effets 3D, rebonds ou animations décoratives.
-   Aucun délai artificiel avant une action.
-   Les animations ne doivent jamais ralentir les opérations.
-   Respecter autant que possible les préférences Windows de réduction
    des animations.

**La qualité premium vient de la précision, de la cohérence et de la
fluidité, pas de la quantité d'animations.**

------------------------------------------------------------------------

## 15. Icônes et identité de marque

-   Utiliser une famille d'icônes cohérente, simple et lisible.
-   Préférer des pictogrammes linéaires, de même épaisseur.
-   Chaque icône importante doit être accompagnée d'un libellé,
    particulièrement dans la navigation.
-   Ne pas mélanger emojis, icônes 3D et pictogrammes professionnels.
-   Ne pas utiliser des caractères Unicode aléatoires comme substituts
    d'icônes.
-   Vérifier la licence de toute bibliothèque ou police d'icônes avant
    intégration.
-   Ne pas ajouter de dépendance payante.

Le logo fourni doit être utilisé comme ressource de marque, avec une
taille et une zone de respiration cohérentes. Ne pas le placer dans
chaque carte ou formulaire.

------------------------------------------------------------------------

## 16. Accessibilité et ergonomie Windows

-   Tester les résolutions courantes et la mise à l'échelle Windows à
    100 %, 125 % et 150 %.
-   Éviter les textes trop petits.
-   Assurer un contraste suffisant.
-   Permettre la navigation clavier avec Tab et Shift+Tab.
-   Définir un ordre de tabulation logique.
-   Utiliser Entrée pour l'action principale uniquement lorsque cela ne
    crée pas de risque.
-   Prévoir une indication visible du focus clavier.
-   Ne pas communiquer un état uniquement par la couleur.
-   Garder des zones cliquables confortables.
-   Éviter les fenêtres qui s'ouvrent hors écran.
-   Tester avec une souris et uniquement au clavier.

L'application doit rester utilisable sur un écran de bureau standard,
sans exiger un écran haute résolution.

------------------------------------------------------------------------

## 17. Contraintes techniques liées à WinForms

La qualité visuelle doit rester compatible avec une application WinForms
maintenable.

### Recommandations

-   Centraliser les couleurs, tailles, espacements et styles dans un
    thème partagé.
-   Créer des composants réutilisables pour les boutons, champs, cartes
    KPI, badges, en-têtes et dialogues.
-   Éviter de redéfinir le style de chaque contrôle indépendamment.
-   Utiliser les mécanismes de mise en page WinForms
    (`TableLayoutPanel`, `FlowLayoutPanel`, ancrage et docking) lorsque
    pertinents.
-   Gérer correctement le redimensionnement et le DPI.
-   Éviter les positions absolues partout.
-   Éviter les bibliothèques d'interface tierces payantes.
-   Ne pas introduire WPF, Electron, WebView ou une nouvelle technologie
    d'interface uniquement pour obtenir un rendu plus moderne.
-   Si un contrôle personnalisé est nécessaire, le construire une fois,
    le tester, puis le réutiliser.
-   Séparer le code de présentation de la logique métier déjà existante.

### Performance

-   Éviter les animations lourdes et les effets de transparence coûteux.
-   Ne pas recharger inutilement toutes les données après chaque
    interaction.
-   Garder l'interface réactive pendant les opérations de sauvegarde ou
    d'export.
-   Afficher un indicateur de progression uniquement lorsqu'une
    opération dure suffisamment longtemps pour le justifier.

------------------------------------------------------------------------

## 18. États à concevoir pour chaque écran

Ne concevoir pas uniquement l'écran idéal rempli de données. Chaque
écran doit prévoir les situations réelles suivantes :

  -----------------------------------------------------------------------
  État                                Comportement attendu
  ----------------------------------- -----------------------------------
  Initial                             L'écran est prêt et lisible.

  Chargement                          Indication discrète si nécessaire.

  Vide                                Message clair et action utile si
                                      applicable.

  Données présentes                   Présentation structurée.

  Recherche sans résultat             Expliquer qu'aucun résultat ne
                                      correspond.

  Erreur                              Message compréhensible et
                                      possibilité de réessayer si
                                      pertinent.

  Action réussie                      Confirmation visible.

  Action invalide                     Erreur proche du champ ou de
                                      l'action.

  Contrôle désactivé                  Apparence distincte mais lisible.
  -----------------------------------------------------------------------

------------------------------------------------------------------------

## 19. Méthode de refonte recommandée

Ne pas refaire tous les écrans en une seule fois sans validation.

Procéder par étapes :

### Étape 1 --- Audit de l'existant

-   Examiner les formulaires WinForms existants.
-   Identifier les contrôles et écrans déjà reliés à la logique métier.
-   Identifier les éléments visuels incohérents.
-   Repérer les risques de régression.
-   Ne pas modifier la logique métier pendant cet audit.

### Étape 2 --- Fondations visuelles

-   Mettre en place la palette.
-   Définir la typographie.
-   Définir les espacements.
-   Créer les composants réutilisables.
-   Construire la fenêtre principale et la navigation.

### Étape 3 --- Écrans prioritaires

Refondre dans cet ordre : 1. Fenêtre principale et navigation. 2.
Tableau de bord. 3. Rappels / Relances. 4. Liste et fiche client. 5.
Contrats. 6. Paiements. 7. Motos / Stock. 8. Documents. 9. Sauvegardes
et paramètres.

### Étape 4 --- Finition

-   États vides et erreurs.
-   Dialogues de confirmation.
-   Survols, focus et micro-interactions.
-   Mise à l'échelle DPI.
-   Cohérence des tableaux et formulaires.
-   Vérification des impressions.

### Étape 5 --- Validation

Après chaque écran : - vérifier les actions ; - vérifier les données
affichées ; - vérifier que les règles métier n'ont pas changé ; -
vérifier les tailles et alignements ; - tester les cas d'erreur ; -
vérifier le clavier et le redimensionnement.

------------------------------------------------------------------------

## 20. Critères d'acceptation du design

La refonte ne sera considérée comme terminée que si les critères
suivants sont respectés :

### Identité visuelle

-   [ ] Le logo Alliance Capital est correctement intégré et non
    déformé.
-   [ ] La palette est cohérente avec le logo.
-   [ ] Le rouge est utilisé avec retenue.
-   [ ] Les écrans ont une identité homogène.

### Qualité visuelle

-   [ ] Aucun écran ne ressemble à un formulaire Windows brut ou daté.
-   [ ] Les alignements et espacements sont cohérents.
-   [ ] Les tableaux sont lisibles.
-   [ ] Les formulaires sont aérés.
-   [ ] Les boutons ont une hiérarchie claire.
-   [ ] Les statuts sont immédiatement compréhensibles.

### Ergonomie

-   [ ] La secrétaire identifie rapidement l'action principale.
-   [ ] Les informations financières prioritaires sont faciles à
    trouver.
-   [ ] Les erreurs sont compréhensibles.
-   [ ] Les opérations sensibles sont confirmées.
-   [ ] Les listes disposent d'états vides et de recherche lisibles.
-   [ ] Les actions fréquentes demandent le minimum de manipulations.

### Compatibilité

-   [ ] L'application reste utilisable à 100 %, 125 % et 150 % de mise à
    l'échelle.
-   [ ] La fenêtre est redimensionnable sans chevauchement majeur.
-   [ ] La navigation clavier est correcte.
-   [ ] Les performances restent fluides sur le PC cible.

### Non-régression

-   [ ] Aucun calcul métier n'a été modifié.
-   [ ] Aucun statut métier n'a été modifié.
-   [ ] Aucun champ ou historique nécessaire n'a été supprimé.
-   [ ] Les opérations de création, modification, paiement, annulation
    et sauvegarde fonctionnent toujours.
-   [ ] Les tests métier existants passent toujours.

------------------------------------------------------------------------

## 21. Instruction finale à l'assistant de développement

Tu interviens maintenant comme **Senior UI/UX Designer spécialisé dans
les logiciels Desktop de gestion financière et comme développeur
WinForms expérimenté**.

Ta mission est de faire évoluer l'interface existante vers une
expérience premium, professionnelle et très simple à utiliser, en
respectant strictement le présent document.

Avant toute modification : 1. Examine la structure réelle du projet et
les formulaires existants. 2. Identifie les écrans et composants
concernés. 3. Comprends comment chaque écran est relié à la logique
métier. 4. Propose un plan de refonte progressif. 5. Signale toute
difficulté technique ou contradiction avant de modifier le comportement
existant.

Pendant le travail : - Conserve la logique métier validée. - Ne crée pas
de fonctionnalités non demandées. - Ne remplace pas une architecture
fonctionnelle qui marche pour des raisons purement esthétiques. -
N'ajoute aucune dépendance payante ou abonnement. - Privilégie les
composants réutilisables et un thème centralisé. - Ne livre pas une
simple maquette : le design doit être réellement intégré aux formulaires
fonctionnels. - Ne déclare pas un écran terminé sans l'avoir exécuté et
vérifié.

**Niveau de qualité attendu :** une application Desktop de gestion au
rendu premium, cohérent avec l'identité Alliance Capital, agréable à
utiliser au quotidien, lisible, rapide, fiable et accessible à une
secrétaire non technicienne.

**Règle d'or : une interface impressionnante par sa qualité et sa
simplicité, jamais par sa complexité.**
