# Évolutions métier Alliance Capital

## Contrats et rappels

Le crédit propose trois mois, modifiables entre un et douze. La somme initiale convenue doit avoir été intégralement enregistrée à la date de remise de la moto. Le tempérament propose six ou douze mois. Il faut avoir intégralement réglé le contrat à la date de remise. Les corrections de paiement et de remise vérifient aussi cette condition. Les conditions d'annulation existantes s'appliquent, y compris le retour physique si la moto avait été remise et le blocage de l'annulation lorsqu'un paiement figure dans l'historique.

Le premier paiement enregistré fixe le calendrier. La date de ce paiement reste l'ancre même après une correction administrative. Les échéances tombent tous les 30 jours. Le premier rappel intervient la veille de chaque échéance et la relance est hebdomadaire à compter du lendemain de l'échéance. Pour un premier paiement le 11 novembre, les premières dates sont donc le 10 décembre pour le rappel et le 11 décembre pour l'échéance.

Le prix sert de base au calcul du tempérament. Les versements apurent les échéances déjà fixées dans l'ordre des dates. L'excédent est réparti sur le solde des échéances à venir en conservant leurs dates. Pour le crédit, la somme initiale est déduite de la base de l'échéancier et les versements comblent cette somme en priorité. Les montants restent en FCFA entiers. Les premiers versements à venir absorbent le reste de la division entière, à raison d'un franc par échéance. Une échéance est fixée dès la date de son rappel, puis son montant restant évolue au fil des versements.

Le statut de traitement d'un rappel dépend d'une action explicite. Une échéance régularisée cesse de produire des relances. Les rappels déjà enregistrés restent visibles et traitables après la régularisation. Les contrats antérieurs restent identifiés comme historiques et suivent leur calendrier d'origine.

## Dossiers et documents

Les nouvelles fiches exigent la CNIB, la localisation et une photo du domicile. Les champs facultatifs du témoin et les champs absents des dossiers historiques peuvent rester vides. La localisation est conservée localement. La photo JPEG ou PNG est validée par le moteur documentaire, puis ses octets sont enregistrés dans la base SQLite locale avec la fiche. Ce stockage permet une écriture atomique et évite un chemin temporaire ou un fichier orphelin. Les photos et valeurs personnelles restent hors de l'audit.

Le dossier client réunit les informations du client et du témoin, les contrats, les soldes, l'accès aux paiements et les documents rattachés. Le suivi des remises est distinct pour la plaque provisoire, le récépissé et la plaque définitive. Il enregistre uniquement les dates déclarées pour des remises effectives. Les dossiers documentaires existants et leurs fichiers restent accessibles selon leurs associations actuelles. Les données de dépenses et d'approbation associées sont conservées en base.

## Récupération administrateur

Lors de l'initialisation, choisissez le nom du compte administrateur, ses identifiants et sa phrase. Sur une base existante, connectez-vous et ouvrez « Changer le mot de passe » pour enregistrer les moyens de récupération du compte existant. Une phrase présente d'un seul caractère est acceptée. Préférez une phrase difficile à deviner et conservez-la séparément du code aléatoire. Si le mot de passe, la phrase et le code sont tous perdus, le compte peut devenir irrécupérable.

À l'initialisation ou au renouvellement, le code est généré et affiché avant toute écriture. Retapez le code conservé pour confirmer. En cas de fermeture avant confirmation, l'état précédent reste utilisable. Après confirmation, la vérification du moyen actuel, l'écriture du nouvel identifiant et des nouvelles empreintes, et l'audit se font dans une transaction. La nouvelle révision révoque les sessions au prochain contrôle. Les deux méthodes de récupération partagent une limite de cinq échecs avant une pause de soixante secondes, enregistrée dans SQLite.

La phrase est conservée sous forme d'empreinte PBKDF2 salée, et le code de 192 bits sous forme d'empreinte SHA-256. Seule la génération courante est vérifiée. La répétition immédiate de la phrase est refusée. Si l'utilisateur choisit de nouveau une phrase d'une génération plus ancienne, elle redevient valide. Les anciennes empreintes de phrase sont écartées pour éviter de multiplier les vérifications et les cibles d'attaques hors ligne.

## Migrations et qualification

Les migrations de la version 4 vers la version 7 sont additives et regroupées dans une transaction SQLite au démarrage. La v5 ajoute le type, la somme initiale et l'ancre des contrats. La v6 ajoute l'échéance des rappels, le suivi des trois remises et les champs du dossier client. La v7 ajoute les empreintes et compteurs de récupération. Les prototypes de sauvegarde v3 restent hors du parcours applicatif.

Avant de démarrer sur une base réelle, qualifier la migration sur une copie de la base et du répertoire de documents. Sur Windows 11, vérifier les parcours de connexion et récupération, de création et modification d'une fiche, de règlement, de livraison et de suivi documentaire à 1366×768 et 1920×1080, à 100 %, 125 % et 150 %. Confirmer l'accès au clavier et la visibilité des commandes et textes longs.
