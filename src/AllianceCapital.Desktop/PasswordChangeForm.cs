using AllianceCapital.Application.Security;
using AllianceCapital.Desktop.Theme;

namespace AllianceCapital.Desktop;

internal sealed class PasswordChangeForm : StyledForm
{
    private readonly TextBox _current=new(){UseSystemPasswordChar=true,MaxLength=256};
    private readonly TextBox _newPassword=new(){UseSystemPasswordChar=true,MaxLength=256};
    private readonly TextBox _confirmation=new(){UseSystemPasswordChar=true,MaxLength=256};
    public PasswordChangeForm(SessionService sessions,string token)
    {
        Text="Changer mon mot de passe";Size=new Size(520,450);MinimumSize=new Size(400,350);StartPosition=FormStartPosition.CenterParent;
        var fields=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new Padding(24)};Controls.Add(fields);
        void Field(string title,TextBox field){fields.Controls.Add(new Label{Text=title,AutoSize=true});fields.Controls.Add(field);}
        fields.Controls.Add(new Label{Text="Après modification, reconnectez-vous avec le nouveau mot de passe.",AutoSize=true,MaximumSize=new Size(400,0)});
        fields.Controls.Add(WorkspaceLayout.Section("Vérification du compte"));
        Field("Mot de passe actuel",_current);
        fields.Controls.Add(WorkspaceLayout.Section("Nouveau mot de passe"));Field("Nouveau mot de passe (12 caractères minimum)",_newPassword);Field("Confirmer le nouveau mot de passe",_confirmation);
        var save=new Button{Text="Enregistrer le mot de passe",AutoSize=true};UiTheme.AddBottomAction(this,save);
        save.Click+=(_,_)=>
        {
            try
            {
                if (sessions.IsAdministrator(token))
                {
                    if (_newPassword.Text != _confirmation.Text || _newPassword.Text.Length < 12)
                        throw new ArgumentException("Saisissez et confirmez un mot de passe de 12 caractères minimum.");
                    using var recovery = new RecoverySetupForm();
                    if (recovery.ShowDialog(this) != DialogResult.OK) return;
                    sessions.RenewAdministrator(token,_current.Text,_newPassword.Text,recovery.Setup!);
                }
                else sessions.ChangeOwnPassword(token,_current.Text,_newPassword.Text,_confirmation.Text);
                _current.Clear();_newPassword.Clear();_confirmation.Clear();
                MessageBox.Show(this,"Mot de passe modifié. Veuillez vous reconnecter.","Alliance Capital",MessageBoxButtons.OK,MessageBoxIcon.Information);
                DialogResult=DialogResult.OK;Close();
            }
            catch(UnauthorizedAccessException){MessageBox.Show(this,"Session expirée ou mot de passe actuel incorrect.","Vérification",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            catch(ArgumentException e){MessageBox.Show(this,e.Message,"Vérification",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            catch(Exception){MessageBox.Show(this,"Impossible de modifier le mot de passe.","Erreur",MessageBoxButtons.OK,MessageBoxIcon.Error);}
        };
    }
}
