using AllianceCapital.Domain.Reminders;
using AllianceCapital.Desktop.Theme;
using AllianceCapital.Application.Contracts;
using AllianceCapital.Application.Approvals;
using AllianceCapital.Application.Payments;

namespace AllianceCapital.Desktop;

internal sealed class PaymentForm : StyledForm
{
    private readonly PaymentService _service;private readonly ApprovalService _approvals;private readonly string _token;private readonly ContractRecord _contract;
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,AllowUserToAddRows=false,BackgroundColor=Color.White,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    public PaymentForm(PaymentService service,ApprovalService approvals,string token,ContractRecord contract)
    {
        _service=service;_approvals=approvals;_token=token;_contract=contract;Text=$"Paiements — {contract.ShortReference}";Size=new(950,550);StartPosition=FormStartPosition.CenterParent;
        var top=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=1,RowCount=2,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new(12,8,12,8)};
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var label=new Label{Text=$"{contract.ClientName} — Prix {contract.Price:N0} FCFA — Versé {contract.Paid:N0} FCFA — Reste {contract.Remaining:N0} FCFA",AutoSize=true};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true};
        var add=new Button{Text="Enregistrer un paiement",AutoSize=true};var correction=new Button{Text="Demander une correction",AutoSize=true};
        var schedule = new Button { Text="Voir les échéances",Visible=contract.FirstPaymentDate is not null };
        schedule.Click += (_, _) => ShowSchedule();
        actions.Controls.AddRange([add,correction,schedule]);top.Controls.Add(label,0,0);top.Controls.Add(actions,0,1);
        top.SizeChanged+=(_,_)=>label.MaximumSize=new Size(Math.Max(1,top.ClientSize.Width-top.Padding.Horizontal),0);
        correction.Click+=(_,_)=>RequestCorrection();Controls.Add(_grid);Controls.Add(top);
        add.Click+=(_,_)=>Add();Shown+=(_,_)=>RefreshHistory();
    }
    private void RefreshHistory(){try{_grid.DataSource=_service.History(_token,_contract.Id).Select(p=>new PaymentRow(p)).ToList();}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Impossible de charger les paiements.");}}
    private sealed class PaymentRow(PaymentHistoryItem p)
    {
        [System.ComponentModel.Browsable(false)]public PaymentHistoryItem Record{get;}=p;
        public string Référence=>Record.Reference;public DateOnly Date=>Record.Date;public long Montant=>Record.Amount;public string Mode=>Record.Method;public string Statut=>Record.Reversed?"Annulé":"Valide";
    }
    private void ShowSchedule()
    {
        if (_contract.FirstPaymentDate is not { } anchor) return;
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var payments = _service.History(_token,_contract.Id)
                .Where(p=>!p.Reversed && p.Date<=today).Select(p=>new ScheduledPayment(p.Date,p.Amount));
            var schedule = MonthlySchedule.Calculate(anchor,_contract.Months,_contract.Price,_contract.InitialAmount,payments);
            using var window = new StyledForm { Text="Échéances du contrat",Size=new(620,520),StartPosition=FormStartPosition.CenterParent };
            window.Controls.Add(new DataGridView
            {
                Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
                AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
                DataSource=schedule.Select(e=>new { Échéance=e.Due.ToString("d"),Prévu=e.Amount,Reste=e.Unpaid }).ToList()
            });
            window.ShowDialog(this);
        }
        catch (Exception) { MessageBox.Show("Impossible d’afficher les échéances."); }
    }

    private void RequestCorrection()
    {
        if(_grid.CurrentRow?.DataBoundItem is not PaymentRow selected){MessageBox.Show("Sélectionnez un paiement.");return;}
        if(selected.Record.Reversed){MessageBox.Show("Ce paiement a déjà été annulé ou corrigé.");return;}
        using var editor=new PaymentCorrectionEditor(selected.Record);if(editor.ShowDialog(this)!=DialogResult.OK)return;
        try{_approvals.RequestPayment(_token,new(selected.Record.Id,editor.Amount,editor.Date,editor.Method,editor.Reference,editor.Notes,editor.Reason));MessageBox.Show("Demande transmise à l'administrateur.");}
        catch(ArgumentException e){MessageBox.Show(e.Message);}catch(InvalidOperationException e){MessageBox.Show(e.Message);}catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}catch(Exception){MessageBox.Show("Demande non enregistrée. Vérifiez qu'aucune demande n'est déjà en attente.");}
    }
    private PaymentRequest? _pendingPayment;
    private void Add()
    {
        using var editor=new PaymentEditor(_contract);if(editor.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var request = PaymentService.Validate(new(_pendingPayment?.OperationId ?? Guid.NewGuid().ToString("N"),
                _contract.Id,editor.Amount,editor.Date,editor.Method,editor.TransactionReference,editor.Notes));
            if (_pendingPayment is not null && request != _pendingPayment)
                request = request with { OperationId = Guid.NewGuid().ToString("N") };
            _pendingPayment = request;
            var receipt = _service.Record(_token,request);
            _pendingPayment = null;
            MessageBox.Show($"Paiement de {receipt.Amount:N0} FCFA enregistré. Nouveau solde : {receipt.NewBalance:N0} FCFA.");
            DialogResult=DialogResult.OK;Close();
        }
        catch(ArgumentOutOfRangeException){MessageBox.Show("Le montant doit être positif et ne peut dépasser le reste à payer.");}
        catch(UnauthorizedAccessException){MessageBox.Show("Session expirée.");Close();}
        catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");}
        catch(InvalidOperationException e){MessageBox.Show(e.Message);}
        catch(Exception){MessageBox.Show("Paiement non enregistré. Vérifiez les données et réessayez.");}
    }
}
internal sealed class PaymentEditor : StyledForm
{
    private readonly TextBox _amount=new(),_method=new(),_reference=new(),_notes=new();private readonly DateTimePicker _date=new(){Format=DateTimePickerFormat.Short};
    public long Amount=>long.Parse(_amount.Text);public DateOnly Date=>DateOnly.FromDateTime(_date.Value);public string Method=>_method.Text;public string TransactionReference=>_reference.Text;public string Notes=>_notes.Text;
    public PaymentEditor(ContractRecord contract)
    {
        Text="Enregistrer un paiement";Size=new(520,550);StartPosition=FormStartPosition.CenterParent;var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new(24)};Controls.Add(panel);
        void Field(string label,Control c){panel.Controls.Add(new Label{Text=label,AutoSize=true,Margin=new(0,8,0,3)});panel.Controls.Add(c);}
        panel.Controls.Add(new Label { Text=$"{contract.ClientName} — {contract.ShortReference}\nPrix : {contract.Price:N0} FCFA    Versé : {contract.Paid:N0} FCFA\nReste à payer : {contract.Remaining:N0} FCFA", AutoSize=true, ForeColor=UiTheme.Text, Margin=new Padding(0,0,0,12) });
        Field("Montant FCFA *",_amount);Field("Date *",_date);Field("Mode de paiement *",_method);Field("Référence de transaction",_reference);Field("Observation",_notes);
        var save=new Button{Text="Enregistrer le paiement",AutoSize=true,Margin=new(0,16,0,0)};save.Click+=(_,_)=>{if(!long.TryParse(_amount.Text,out var amount)||amount<=0||string.IsNullOrWhiteSpace(_method.Text)){MessageBox.Show("Saisissez un montant entier positif et le mode de paiement.");return;}try{_ = PaymentService.Validate(new("validation",contract.Id,amount,Date,_method.Text,_reference.Text,_notes.Text));}catch(ArgumentException e){MessageBox.Show(e.Message,"Vérification");return;}DialogResult=DialogResult.OK;Close();};UiTheme.AddBottomAction(this,save);
    }
}
