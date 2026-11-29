using AllianceCapital.Application.Documents;
using AllianceCapital.Application.Reminders;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Clients;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Stock;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Payments;
using AllianceCapital.Application.Security;

namespace AllianceCapital.Desktop;

internal sealed class LoginForm : StyledForm
{
    private readonly IAccountService _accounts;
    private readonly SessionService _sessions;
    private readonly ClientService _clients;
    private readonly MotorcycleService _motorcycles;
    private readonly ContractService _contracts;
    private readonly PaymentService _payments;
    private readonly ApprovalService _approvals;

    private readonly ReminderService _reminders;
    private readonly AllianceCapital.Application.Dashboard.DashboardAnalytics _dashboard;
    private readonly RegistrationService _registrations;
    private readonly TableLayoutPanel _panel;
    private readonly Image _logo;
    private readonly TextBox _username = new();
    private readonly TextBox _password = new() { UseSystemPasswordChar = true };
    private readonly TextBox _adminName = new() { MaxLength=100 };
    private readonly TextBox _adminPassword = new() { UseSystemPasswordChar = true };
    private readonly TextBox _adminConfirm = new() { UseSystemPasswordChar = true };
    private readonly TextBox _standardPassword = new() { UseSystemPasswordChar = true };
    private readonly TextBox _standardConfirm = new() { UseSystemPasswordChar = true };
    public LoginForm(IAccountService accounts, SessionService sessions, ClientService clients, MotorcycleService motorcycles, ContractService contracts, PaymentService payments, ApprovalService approvals, ReminderService reminders, RegistrationService registrations, AllianceCapital.Application.Dashboard.DashboardAnalytics dashboard)
    {
        _dashboard=dashboard; _accounts = accounts; _sessions = sessions; _clients = clients; _motorcycles = motorcycles; _contracts = contracts; _payments = payments; _approvals = approvals;  _reminders = reminders; _registrations = registrations;
        Text = "Alliance Capital — Connexion"; StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(480, 540); Size = new Size(550, 660); Font = new Font("Segoe UI", 10);
#if ALLIANCE_DEMO
        Text = "Alliance Capital — Connexion TEST";
#endif
        BackColor = Color.FromArgb(245, 247, 250);
        using (var stream = typeof(LoginForm).Assembly.GetManifestResourceStream("AllianceCapital.OfficialLogo") ?? throw new InvalidOperationException("Logo officiel introuvable."))
        using (var image = Image.FromStream(stream)) _logo = new Bitmap(image);
        Disposed += (_, _) => _logo.Dispose();
        _panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true, Padding = new Padding(32) };
        var center = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,BackColor=UiTheme.Page };
        center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        center.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,480));
        center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        center.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        center.Controls.Add(_panel,1,0); Controls.Add(center);
        center.ClientSizeChanged+=(_,_)=>center.ColumnStyles[1].Width=Math.Min(center.ClientSize.Width,LogicalToDeviceUnits(500));
        _panel.BackColor=UiTheme.Card;
        ShowStep();
    }
    private void AddLabel(string text) => _panel.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(0, 14, 0, 4) });
    private void AddField(string label, TextBox field) { AddLabel(label); field.Width = 360; field.Anchor = AnchorStyles.Left | AnchorStyles.Right; _panel.Controls.Add(field); }
    private void ShowStep()
    {
        _panel.Controls.Clear();
        var brand=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new(8),BackColor=UiTheme.Navy };
        brand.Controls.Add(new PictureBox { Image=_logo,SizeMode=PictureBoxSizeMode.Zoom,Size=new(56,56),AccessibleName="Logo Alliance Capital" });
        brand.Controls.Add(new Label { Text="Alliance Capital",AutoSize=true,Font=UiTheme.Heading,ForeColor=Color.White,Margin=new(10,12,0,0) });
        SignatureSurface.AccentRule(brand,bottom:true);
        _panel.Controls.Add(brand);
#if ALLIANCE_DEMO
        AddLabel("Mode TEST — données fictives uniquement");
#else
        _panel.Controls.Add(new Label { Text = "Version en développement — ne pas utiliser de données réelles", AutoSize = true, ForeColor = Color.DarkRed });
#endif
        if (!_accounts.IsInitialized())
        {
            _panel.Controls.Add(WorkspaceLayout.Section("Création des comptes"));
            AddLabel("Initialisation : choisissez deux mots de passe différents, de 12 caractères minimum.");
            AddField("Nom du compte administrateur",_adminName);
            AddField("Mot de passe administrateur", _adminPassword); AddField("Confirmer le mot de passe administrateur", _adminConfirm);
            AddField("Mot de passe secrétaire", _standardPassword); AddField("Confirmer le mot de passe secrétaire", _standardConfirm);
            var button = Button("Créer les comptes"); button.Click += (_, _) => InitializeAccounts(); _panel.Controls.Add(button);
        }
        else
        {
            _panel.Controls.Add(WorkspaceLayout.Section("Connexion")); AddField("Compte", _username); AddField("Mot de passe", _password);
            var button = Button("Se connecter"); button.Click += (_, _) => Login(); _panel.Controls.Add(button); AcceptButton = button;
            var forgot = Button("Mot de passe oublié ?");
            forgot.Click += (_, _) =>
            {
                using var dialog = new ForgottenPasswordForm((IAdministratorRecovery)_accounts,_username.Text);
                dialog.ShowDialog(this);
            };
            _panel.Controls.Add(forgot);
        }
    }
    private static Button Button(string label) { var button=new Button{Text=label}; UiTheme.StyleButton(button); return button; }
    private void InitializeAccounts()
    {
        try
        {
            if (_adminPassword.Text != _adminConfirm.Text || _standardPassword.Text != _standardConfirm.Text) throw new ArgumentException("Les confirmations ne correspondent pas.");
            if (string.IsNullOrWhiteSpace(_adminName.Text) || _adminPassword.Text.Length < 12 || _standardPassword.Text.Length < 12)
                throw new ArgumentException("Renseignez le nom de l’administrateur et les deux mots de passe.");
            using var recovery = new RecoverySetupForm();
            if (recovery.ShowDialog(this) != DialogResult.OK) return;
            ((IAdministratorRecovery)_accounts).Initialize(_adminName.Text,_adminPassword.Text,_standardPassword.Text,recovery.Setup!);
            _adminPassword.Clear(); _adminConfirm.Clear(); _standardPassword.Clear(); _standardConfirm.Clear();
            MessageBox.Show("Comptes créés. Vous pouvez vous connecter."); ShowStep();
        }
        catch (ArgumentException ex) { MessageBox.Show(ex.Message, "Vérification", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        catch (Exception) { MessageBox.Show("Impossible de créer les comptes.", "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    private void Login()
    {
        try
        {
            var token = _sessions.Login(_username.Text, _password.Text); _password.Clear();
            if (token is null) { MessageBox.Show("Compte ou mot de passe incorrect. Après plusieurs échecs, patientez 30 secondes avant de réessayer."); return; }
            if (_sessions.RequiresPasswordChange(token))
            {
                MessageBox.Show(this,"Vous devez remplacer votre mot de passe temporaire avant de poursuivre.","Changement obligatoire",MessageBoxButtons.OK,MessageBoxIcon.Information);
                using var change=new PasswordChangeForm(_sessions,token);
                change.ShowDialog(this);_sessions.Logout(token);return;
            }
            Hide();
            try { using var window = new MainShell(_clients, _motorcycles, _contracts, _payments, _approvals, _reminders, _registrations, _sessions, token, _dashboard); window.ShowDialog(this); }
            finally { _sessions.Logout(token); Show(); }
        }
        catch (Exception) { MessageBox.Show("Connexion impossible. Veuillez réessayer."); }
    }
}
