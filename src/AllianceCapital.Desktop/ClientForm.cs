using AllianceCapital.Application.Documents;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Stock;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;

namespace AllianceCapital.Desktop;

internal sealed class ClientForm : StyledForm
{
    private readonly ClientService _clients; private readonly string _token;
    private readonly TextBox _search = new() { Width = 260 };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = true, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AllowUserToAddRows = false, BackgroundColor = Color.White };
    public ClientForm(ClientService clients, MotorcycleService motorcycles, ContractService contracts, PaymentService payments, ApprovalService approvals, RegistrationService registrations, string token, bool administrator, bool embedded = false)
    {
        _clients = clients; _token = token; Text = "Alliance Capital — Clients";
        StartPosition = FormStartPosition.CenterParent; Size = new Size(1050, 700); MinimumSize = new Size(700, 500); Font = new Font("Segoe UI", 10);
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), WrapContents = true };
        var find = new Button { Text = "Rechercher", AutoSize = true }; var add = new Button { Text = "Nouveau client", AutoSize = true }; var edit = new Button { Text = "Ouvrir le dossier", AutoSize = true };
        var stock = new Button { Text = "Motos", AutoSize = true }; var sales = new Button { Text = "Contrats", AutoSize = true };
        stock.Click += (_, _) => { using var window = new StockForm(motorcycles, contracts, token); window.ShowDialog(this); };
        sales.Click += (_, _) => { using var window = new ContractForm(contracts, clients, motorcycles, payments, approvals, registrations, token, administrator); window.ShowDialog(this); };
        var review = new Button { Text = "Demandes", AutoSize = true };
        review.Click += (_, _) => { using var window = new ApprovalForm(approvals, token,canDecide:administrator); window.ShowDialog(this); };
        if(embedded) top.Controls.AddRange([_search, find, add]);
        else top.Controls.AddRange([_search, find, add, stock, sales, review]); Controls.Add(_grid); Controls.Add(top);
        _grid.AccessibleDescription="Aucun client pour cette recherche.";
        WorkspaceLayout.Search(_search,find,"Nom, téléphone ou référence");
        Controls.Add(WorkspaceLayout.Selection(_grid,()=>_grid.CurrentRow?.DataBoundItem is ClientRow row
            ? $"{row.Record.DisplayName}    ·    {row.Téléphone}" : null,edit));
        find.Click += (_, _) => RefreshList(); add.Click += (_, _) => Create(); edit.Click += (_, _) => OpenDossier();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenDossier(); };
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;

        void OpenDossier()
        {
            if (_grid.CurrentRow?.DataBoundItem is not ClientRow selected)
            {
                MessageBox.Show("Sélectionnez un client.");
                return;
            }
            try
            {
                using var folder = new ClientDossier(clients,contracts,payments,approvals,registrations,token,selected.Record);
                folder.ShowDialog(this);
                RefreshList();
            }
            catch (Exception) { MessageBox.Show("Impossible d’ouvrir le dossier."); }
        }
        Shown += (_, _) => RefreshList();
    }
    private void RefreshList()
    {
        try { _grid.DataSource = _clients.Search(_token, _search.Text).Select(c => new ClientRow(c)).ToList(); }
        catch (UnauthorizedAccessException) { MessageBox.Show("Session expirée. Reconnectez-vous."); Close(); }
        catch (Exception) { MessageBox.Show("Impossible de charger les clients."); }
    }
    private void Create()
    {
        using var form = new ClientEditor(null);
        while (form.ShowDialog(this) == DialogResult.OK)
        {
            try
            {
                _clients.Create(_token, form.Value);
                RefreshList(); return;
            }
            catch (ArgumentException ex) { MessageBox.Show(ex.Message); }
            catch (UnauthorizedAccessException) { MessageBox.Show("Session expirée. Reconnectez-vous."); Close(); return; }
            catch (Exception) { MessageBox.Show("Impossible d'enregistrer le client. Vérifiez les informations et réessayez."); }
        }
    }
    private sealed class ClientRow(ClientRecord record)
    {
        [System.ComponentModel.Browsable(false)] public ClientRecord Record { get; } = record;
        public string Nom => Record.Details.LastName; public string Prénom => Record.Details.FirstName; public string Référence => Record.ShortReference;
        public string Téléphone => Record.Details.Phone1; public string Téléphone2 => Record.Details.Phone2; public string Adresse => Record.Details.Address;
    }
}

internal sealed class ClientEditor : StyledForm
{
    private readonly TextBox[] _fields = Enumerable.Range(0, 9).Select(_ => new TextBox { Dock = DockStyle.Top }).ToArray();
    private readonly Dictionary<int, ComboBox> _countries = new();
    private readonly TextBox _cnib = new(), _location = new(), _witnessCnib = new(), _witnessLocation = new();
    private ClientPhoto? _photo;
    private string Country(int index) => ((InternationalTelephone.Country)_countries[index].SelectedItem!).Region;
    public ClientInput Value => new(_fields[0].Text, _fields[1].Text, _fields[2].Text, _fields[3].Text, _fields[4].Text, _fields[5].Text, _fields[6].Text, _fields[7].Text, _fields[8].Text,
        Country(2), Country(3), Country(7), Country(8),_cnib.Text,_location.Text,_witnessCnib.Text,_witnessLocation.Text,_photo);
    public ClientEditor(ClientInput? input)
    {
        Text = "Fiche client et témoin"; Size = new Size(500, 700); MinimumSize = new Size(400, 400); StartPosition = FormStartPosition.CenterParent;
        // Keep the action outside the scrolling field area so it remains accessible when the
        // window is small or text scales up. Rows size to their controls rather than clipping.
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true, Padding = new Padding(24), GrowStyle = TableLayoutPanelGrowStyle.AddRows };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 64), Padding = new Padding(24, 8, 24, 8) };
        Controls.Add(panel); Controls.Add(actions);
        string[] labels = ["Prénom client", "Nom client", "Téléphone 1", "Téléphone 2", "Adresse ou localité", "Prénom témoin", "Nom témoin", "Téléphone témoin 1", "Téléphone témoin 2"];
        if (input is not null) { string[] values = [input.FirstName,input.LastName,input.Phone1,input.Phone2,input.Address,input.WitnessFirstName,input.WitnessLastName,input.WitnessPhone1,input.WitnessPhone2]; for (int i = 0; i < values.Length; i++) _fields[i].Text = values[i]; }
        for (int i = 0; i < labels.Length; i++)
        {
            if(i==0) panel.Controls.Add(WorkspaceLayout.Section("Identité et coordonnées du client"));
            if(i==5)
            {
                ExtraField("CNIB du client *",_cnib,input?.Cnib);
                ExtraField("Localisation du client *",_location,input?.Location);
                panel.Controls.Add(WorkspaceLayout.Section("Identité et coordonnées du témoin"));
            }
            var field = _fields[i];
            field.AccessibleName=labels[i];
            panel.Controls.Add(new Label { Text = labels[i] + " *", AutoSize = true, Margin = new Padding(0, 8, 0, 3) });
            if (i is 2 or 3 or 7 or 8)
            {
                var country = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, DropDownWidth = 360, AccessibleName = $"Pays — {labels[i]}" };
                foreach (var option in InternationalTelephone.Countries) country.Items.Add(option);
                string region = input is null ? "BF" : InternationalTelephone.RegionForExisting(field.Text);
                for (int j = 0; j < country.Items.Count; j++) if (country.Items[j] is InternationalTelephone.Country option && option.Region == region) { country.SelectedIndex = j; break; }
                if (country.SelectedIndex < 0) throw new InvalidOperationException("Pays par défaut introuvable.");
                _countries.Add(i,country);
                var telephone = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1 };
                telephone.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55)); telephone.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
                telephone.Controls.Add(country, 0, 0); telephone.Controls.Add(field, 1, 0); panel.Controls.Add(telephone);
            }
            else panel.Controls.Add(field);
            field.Enter += (_, _) => panel.ScrollControlIntoView(field);
        }
        void ExtraField(string label, TextBox field, string? initial)
        {
            field.Text = initial ?? "";
            panel.Controls.Add(new Label { Text=label,AutoSize=true });
            panel.Controls.Add(field);
        }


        ExtraField("CNIB du témoin (facultative)",_witnessCnib,input?.WitnessCnib);
        ExtraField("Localisation du témoin (facultative)",_witnessLocation,input?.WitnessLocation);
        panel.Controls.Add(WorkspaceLayout.Section("Photo du domicile"));
        var photo = new Button { Text="Choisir la photo du domicile",AutoSize=true };
        var photoStatus = new Label { Text=input is null ? "Photo obligatoire" : "La photo existante est conservée",AutoSize=true };
        panel.Controls.Add(photo); panel.Controls.Add(photoStatus);
        photo.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter="Images JPEG et PNG|*.jpg;*.jpeg;*.png",CheckFileExists=true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                using var stream = File.OpenRead(dialog.FileName);
                AllianceCapital.Application.Documents.DocumentService.ValidateContentLength(stream.Length);
                var bytes = new byte[(int)stream.Length];
                stream.ReadExactly(bytes);
                _photo = new(Path.GetExtension(dialog.FileName),bytes);
                photoStatus.Text = "Photo sélectionnée";
            }
            catch (Exception) { MessageBox.Show("Impossible de lire cette photo. Taille maximale : 20 Mo."); }
        };
        var originalNames = input is null ? null : new Dictionary<int, string> { [0]=input.FirstName, [1]=input.LastName, [5]=input.WitnessFirstName, [6]=input.WitnessLastName };
        var originalPhones = input is null ? null : new Dictionary<int, string> { [2]=input.Phone1, [3]=input.Phone2, [7]=input.WitnessPhone1, [8]=input.WitnessPhone2 };
        var originalRegions = _countries.ToDictionary(pair => pair.Key, pair => Country(pair.Key));
        var errors = new ErrorProvider { ContainerControl = this, BlinkStyle = ErrorBlinkStyle.NeverBlink };
        Disposed += (_, _) => errors.Dispose();
        foreach (var field in _fields) field.TextChanged += (_, _) => errors.SetError(field, "");
        var save = new Button { Text = "Enregistrer le client", AutoSize = true, AccessibleName = "Enregistrer le client" };
        save.Click += (_, _) =>
        {
            TextBox? firstInvalid = null;
            for (int i = 0; i < _fields.Length; i++)
            {
                string value = _fields[i].Text.Trim();
                bool unchangedHistorical = originalPhones is not null && originalPhones.TryGetValue(i, out var old) &&
                    string.Equals(_fields[i].Text, old, StringComparison.Ordinal) && Country(i) == originalRegions[i];
                bool unchangedName = originalNames is not null && originalNames.TryGetValue(i, out var oldName) && string.Equals(_fields[i].Text, oldName, StringComparison.Ordinal);
                string message = unchangedHistorical || unchangedName ? "" : value.Length == 0 ? $"{labels[i]} est obligatoire." : value.Length > 200 ? $"{labels[i]} : 200 caractères maximum." : "";
                if (message.Length == 0 && !unchangedName && i is (0 or 1 or 5 or 6))
                {
                    try { _ = ClientService.ValidateName(value); }
                    catch (ArgumentException ex) { message = ex.Message; }
                }
                if (message.Length == 0 && _countries.ContainsKey(i) && !unchangedHistorical)
                {
                    try { _ = InternationalTelephone.Normalize(value, Country(i)); }
                    catch (ArgumentException ex) { message = ex.Message; }
                }
                errors.SetError(_fields[i], message);
                if (message.Length > 0 && firstInvalid is null) firstInvalid = _fields[i];
            }
            if (firstInvalid is not null) { panel.ScrollControlIntoView(firstInvalid); firstInvalid.Focus(); return; }
            if (input is null && (_photo is null || string.IsNullOrWhiteSpace(_cnib.Text) || string.IsNullOrWhiteSpace(_location.Text)))
            {
                MessageBox.Show("Renseignez la CNIB, la localisation et la photo du domicile.");
                panel.ScrollControlIntoView(_cnib);
                return;
            }
            DialogResult = DialogResult.OK; Close();
        };
        actions.Controls.Add(save); AcceptButton = save;
        if (input is not null)
        {
            bool invalidExisting = _countries.Any(pair =>
            {
                try { _ = InternationalTelephone.Normalize(_fields[pair.Key].Text, Country(pair.Key)); return false; }
                catch (ArgumentException) { return true; }
            });
            if (invalidExisting) Shown += (_, _) => MessageBox.Show(this,
                "Certains numéros enregistrés ne correspondent pas au plan du pays sélectionné. Ils seront conservés tels quels si vous ne les modifiez pas. Tout nouveau numéro doit être valide.",
                "Vérification des téléphones", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
