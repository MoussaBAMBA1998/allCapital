using AllianceCapital.Application.Security;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class RecoverySetupForm : StyledForm
{
    private readonly TextBox _phrase = new() { UseSystemPasswordChar=true,MaxLength=2048 };
    private readonly TextBox _confirmPhrase = new() { UseSystemPasswordChar=true,MaxLength=2048 };
    private readonly TextBox _code = new() { ReadOnly=true };
    private readonly TextBox _confirmCode = new() { MaxLength=64 };
    public RecoverySetup? Setup { get; private set; }

    public RecoverySetupForm()
    {
        Text = "Moyens de récupération administrateur";
        StartPosition = FormStartPosition.CenterParent;
        Size = new(590,490);
        var fields = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(20) };
        Controls.Add(fields);
        void Add(string text,TextBox box)
        {
            fields.Controls.Add(new Label { Text=text,AutoSize=true });
            fields.Controls.Add(box);
        }
        fields.Controls.Add(new Label { Text="Choisissez une phrase difficile à deviner. Conservez-la et gardez le code dans un endroit sûr.",
            AutoSize=true,MaximumSize=new(430,0) });
        fields.Controls.Add(WorkspaceLayout.Section("Phrase de récupération"));
        Add("Nouvelle phrase de récupération",_phrase);
        Add("Retapez la phrase",_confirmPhrase);
        fields.Controls.Add(WorkspaceLayout.Section("Code de récupération"));
        var generate = new Button { Text="Générer le code" };
        fields.Controls.Add(generate);
        Add("Code à conserver",_code);
        Add("Retapez le code conservé",_confirmCode);
        var save = new Button { Text="Confirmer la conservation",Enabled=false };
        UiTheme.AddBottomAction(this,save);
        void InvalidateCode()
        {
            Setup = null;
            _code.Clear();
            _confirmCode.Clear();
            save.Enabled = false;
        }
        _phrase.TextChanged += (_, _) => InvalidateCode();
        _confirmPhrase.TextChanged += (_, _) => InvalidateCode();
        generate.Click += (_, _) =>
        {
            if (_phrase.Text != _confirmPhrase.Text)
            {
                MessageBox.Show("Les phrases ne correspondent pas.");
                return;
            }
            try { Setup = RecoverySetup.Generate(_phrase.Text); }
            catch (ArgumentException error) { MessageBox.Show(error.Message); return; }
            _code.Text = Setup.Code;
            _confirmCode.Clear();
            save.Enabled = true;
        };
        save.Click += (_, _) =>
        {
            if (Setup is null || !Setup.Code.Equals(_confirmCode.Text.Trim(),StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Le code saisi ne correspond pas au code affiché.");
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
    }
}

internal sealed class ForgottenPasswordForm : StyledForm
{
    public ForgottenPasswordForm(IAdministratorRecovery recovery,string username)
    {
        Text = "Mot de passe administrateur oublié";
        Size = new(540,490);
        StartPosition = FormStartPosition.CenterParent;
        var fields = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(20) };
        Controls.Add(fields);
        var account = new TextBox { Text=username,MaxLength=100 };
        var method = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList };
        method.Items.AddRange(["Phrase de récupération","Code de récupération"]);
        method.SelectedIndex = 0;
        var secret = new TextBox { UseSystemPasswordChar=true,MaxLength=2048 };
        var password = new TextBox { UseSystemPasswordChar=true,MaxLength=256 };
        var confirmation = new TextBox { UseSystemPasswordChar=true,MaxLength=256 };
        void Add(string label,Control field)
        {
            fields.Controls.Add(new Label { Text=label,AutoSize=true });
            fields.Controls.Add(field);
        }
        fields.Controls.Add(WorkspaceLayout.Section("Vérification du compte"));
        Add("Nom du compte administrateur",account);
        Add("Méthode",method);
        Add("Phrase ou code actuel",secret);
        fields.Controls.Add(WorkspaceLayout.Section("Nouveaux accès"));
        Add("Nouveau mot de passe (12 caractères minimum)",password);
        Add("Confirmer le nouveau mot de passe",confirmation);
        var save = new Button { Text="Continuer" };
        UiTheme.AddBottomAction(this,save);
        save.Click += (_, _) =>
        {
            try
            {
                if (password.Text != confirmation.Text || password.Text.Trim().Length == 0 || password.Text.Length < 12)
                    throw new ArgumentException("Saisissez et confirmez un mot de passe de 12 caractères minimum.");
                using var setup = new RecoverySetupForm();
                if (setup.ShowDialog(this) != DialogResult.OK) return;
                recovery.Recover(account.Text,(RecoveryMethod)method.SelectedIndex,secret.Text,password.Text,setup.Setup!);
                secret.Clear();password.Clear();confirmation.Clear();
                MessageBox.Show("Mot de passe renouvelé. Vous pouvez vous reconnecter.");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (UnauthorizedAccessException error) { MessageBox.Show(error.Message); }
            catch (ArgumentException error) { MessageBox.Show(error.Message); }
            catch (Exception) { MessageBox.Show("Impossible de confirmer le renouvellement. Réessayez avec les moyens actuels."); }
        };
    }
}
