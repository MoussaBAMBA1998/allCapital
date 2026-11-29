using AllianceCapital.Application.Security;
using AllianceCapital.Desktop.Theme;
namespace AllianceCapital.Desktop;

internal sealed class PasswordResetForm : StyledForm
{
    public PasswordResetForm(SessionService sessions,string token)
    {
        Text="Réinitialiser le compte standard";Size=new Size(520,460);MinimumSize=new Size(400,350);StartPosition=FormStartPosition.CenterParent;
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new Padding(24)};Controls.Add(panel);
        panel.Controls.Add(new Label{Text="Transmettez le mot de passe temporaire confidentiellement. Le compte standard devra le changer à sa prochaine connexion.",AutoSize=true,MaximumSize=new Size(400,0)});
        TextBox Field(string name){panel.Controls.Add(new Label{Text=name,AutoSize=true,Margin=new Padding(0,12,0,4)});var field=new TextBox{UseSystemPasswordChar=true,MaxLength=256,Width=360};panel.Controls.Add(field);return field;}
        panel.Controls.Add(WorkspaceLayout.Section("Vérification administrateur"));
        var admin=Field("Votre mot de passe administrateur");
        panel.Controls.Add(WorkspaceLayout.Section("Accès temporaire du compte standard"));
        var temporary=Field("Mot de passe temporaire (12 caractères minimum)");var confirm=Field("Confirmer le mot de passe temporaire");
        var save=new Button{Text="Réinitialiser",AutoSize=true};UiTheme.AddBottomAction(this,save);
        save.Click+=(_,_)=>
        {
            try
            {
                sessions.ResetOtherPassword(token,admin.Text,"standard",temporary.Text,confirm.Text);
                admin.Clear();temporary.Clear();confirm.Clear();MessageBox.Show(this,"Compte réinitialisé. Le changement de mot de passe est obligatoire à la prochaine connexion.","Alliance Capital",MessageBoxButtons.OK,MessageBoxIcon.Information);DialogResult=DialogResult.OK;Close();
            }
            catch(UnauthorizedAccessException){MessageBox.Show(this,"Session ou mot de passe administrateur incorrect.","Vérification",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            catch(ArgumentException e){MessageBox.Show(this,e.Message,"Vérification",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            catch(Exception){MessageBox.Show(this,"Impossible de réinitialiser le compte.","Erreur",MessageBoxButtons.OK,MessageBoxIcon.Error);}
        };
    }
}
