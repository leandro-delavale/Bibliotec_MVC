
using System.Security.Claims;
using Bibliotec_MVC___manha.Data;
using Bibliotec_MVC___manha.Models;
using Bibliotec_MVC___manha.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;

namespace Bibliotec_MVC.Controllers;

[Authorize(Roles = "Administrador")]
public class UsuarioController : Controller
{
    private readonly AppDbContext _context;

    // Permite acessar as informações do ambiente da aplicação, como o caminho da pasta wwwroot.
    private readonly IWebHostEnvironment _environment;
    private readonly IPasswordHasher<Usuario> _passwordHasher;

    public UsuarioController(
        AppDbContext context,
        IWebHostEnvironment environment,
        IPasswordHasher<Usuario> passwordHasher)
    {
        _context = context;
        _environment = environment;
        _passwordHasher = passwordHasher;
    }

    // Carrega os cursos cadastrados no banco de dados.
    // O ViewBag utiliza tipagem dinâmica, permitindo criar e acessar as propriedades sem precisar realizar uma conversão explícita de tipo.
    private async Task CarregarCursos()
    {
        ViewBag.Cursos = await _context.Curso
            .OrderBy(c => c.Nome)
            .ToListAsync();
    }

    [HttpGet]
    public async Task<IActionResult> Cadastrar()
    {
        // carrega os cursos cadastrados
        await CarregarCursos();

        // retorna a view com uma view model vazia
        // por boas práticas, é legal retornar a view model para garantir que o model seja inicializado.
        return View(new CadastrarUsuarioViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> Cadastrar(CadastrarUsuarioViewModel model)
    {
        if (model.TipoUsuario != "Aluno" && model.TipoUsuario != "Administrador")
        {
            ModelState.AddModelError("TipoUsuario", "Tipo de usuário inválido.");
        }

        bool emailExiste = await _context.Usuario.AnyAsync(u => u.Email == model.Email);

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este e-mail já está cadastrado.");
        }

        // valida campos específicos de aluno
        if (model.TipoUsuario == "Aluno")
        {
            // valida se o campo está vazio ou se possui espaço em branco
            if (string.IsNullOrWhiteSpace(model.Matricula))
            {
                ModelState.AddModelError("Matricula", "Informe a matrícula.");
            }
            else
            {
                bool matriculaExiste = await _context.Aluno.AnyAsync(a => a.Matricula == model.Matricula);

                if (matriculaExiste)
                {
                    ModelState.AddModelError("Matricula", "Esta matrícula já está cadastrada");
                }
            }

            if (!model.DataNascimento.HasValue)
            {
                ModelState.AddModelError("DataNascimento", "Informe a data de nascimento");
            }
            // valida se a data cadastrada é maior que a data atual
            else if (model.DataNascimento.Value >= DateOnly.FromDateTime(DateTime.Today))
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida.");
            }

            bool cursoExiste = await _context.Curso.AnyAsync(c => c.IdCurso == model.IdCurso);

            if (!cursoExiste)
            {
                ModelState.AddModelError("IdCurso", "Selecione um curso válido.");
            }
        }

        // Valida os campos específicos do administrador
        if (model.TipoUsuario == "Administrador")
        {
            if (string.IsNullOrWhiteSpace(model.NIF))
            {
                ModelState.AddModelError("NIF", "Informe o NIF.");
            }
            else
            {
                bool nifExiste = await _context.Administrador.AnyAsync(a => a.NIF == model.NIF);

                if (nifExiste)
                {
                    ModelState.AddModelError("NIF", "Este NIF já está cadastrado.");
                }
            }
        }

        // verifica a extensão da imagem
        if (model.Foto != null)
        {
            // obtém a extensão do arquivo e converte para letras minúsculas.
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            string[] extensoesPermitidas = { ".jpg", ".jpeg", ".png", ".webp" };

            // Verifica se a extensão do arquivo está entre as permitidas
            // Contains(extensao) -> verifica se determinado valor está dentro do array, retorna true ou false.
            if (!extensoesPermitidas.Contains(extensao))
            {
                ModelState.AddModelError("Foto", "Formato de imagem inválido");
            }
        }

        // Verifica se existem erros de validação
        if (!ModelState.IsValid)
        {
            // temos que carregar os cursos novamente, pois o viewbag não mantém os dados entre as requisições
            // para preencher o select novamente, precisamos chamar CarregarCursos(); novamente
            await CarregarCursos();
            return View(model);
        }

        // Cria um novo usuário
        Usuario usuario = new Usuario
        {
            Nome = model.Nome,
            Email = model.Email,
            DataCadastro = DateTime.Now,
            Excluido = false
        };

        // gera o hash da senha
        usuario.Senha = _passwordHasher.HashPassword(usuario, model.Senha);

        // verifica se uma foto foi enviada
        if (model.Foto != null)
        {
            // Define a pasta onde as fotos serão armazenadas
            // _environment.WebRootPath: retorna o caminho físico da pasta wwwroot
            // Path.Combine(): combina as partes do caminho, utilizando os separadores adequados do sistema operacional.
            // "imgs", "usuarios" -> são as subpastas onde as imagens serão armazenadas.
            var pasta = Path.Combine(_environment.WebRootPath, "imgs", "usuarios");

            // Cria a pasta caso ela não exista
            Directory.CreateDirectory(pasta);

            // Obtém a extensão da imagem (que já validamos antes)
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            // gera um nome único para a imagem
            var nomeArquivo = Guid.NewGuid().ToString() + extensao;

            // Monta o caminho completo do arquivo
            var caminho = Path.Combine(pasta, nomeArquivo);

            // Salva a imagem
            // FileStream: classe utilizada para realizar operações de leitura e escrita em arquivos
            // FileMode.Create: cria um novo arquivo ou sobrescreve um arquivo existente
            using (var stream = new FileStream(caminho, FileMode.Create))
            {
                // CopyToAsync(stream): copia o conteúdo da foto (que o usuário enviou: model.Foto) enviada para o arquivo
                await model.Foto.CopyToAsync(stream);
            }

            // Define o caminho da foto no banco de dados
            usuario.CaminhoFoto = "/imgs/usuarios/" + nomeArquivo;
        }

        // Adiciona o usuário ao contexto
        _context.Usuario.Add(usuario);

        // Cria o registro específico do aluno
        if (model.TipoUsuario == "Aluno")
        {
            Aluno aluno = new Aluno
            {
                IdAlunoNavigation = usuario,
                Matricula = model.Matricula!,
                Celular = model.Celular,
                DataNascimento = model.DataNascimento!.Value,
                IdCurso = model.IdCurso!.Value,
                EmailVerificado = false
            };

            _context.Aluno.Add(aluno);
        }

        // Cria o registro específico do adm
        if (model.TipoUsuario == "Administrador")
        {
            Administrador administrador = new Administrador
            {
                IdAdministradorNavigation = usuario,
                NIF = model.NIF!,
                NivelAcesso = 1
            };

            _context.Administrador.Add(administrador);
        }

        // Salva o usuário e seu respectivo perfil (adm ou aluno)
        await _context.SaveChangesAsync();

        // armazena uma mensagem temporária de sucesso
        // podemos estilizar depois
        TempData["Sucesso"] = "Usuário cadastrado com sucesso";

        return RedirectToAction("Index");

    }

    [HttpGet]
    public async Task<IActionResult> Index(string? busca, int? idCurso, string? tipoUsuario, bool? excluido)
    {
        var consulta = _context.Usuario
        // carrega os dados do curso associado ao aluno
        // Include: carrega um relacionamento direto da entidade principal (Usuario)
        .Include(u => u.Aluno)
            // ThenInclude: carrega um relacionamento da entidade incluída anteriormente (Aluno)
            .ThenInclude(a => a!.IdCursoNavigation)
        .Include(u => u.Administrador)
        // AsQueryale(): Permite construir a consulta antes de executá-la
        // Possibilita adicionar filtros, ordenações e outras condições antes da busca no banco de dados.
        .AsQueryable();

        // Se existir alguma coisa na busca, vai procurar por email, nome ou curso
        if (!string.IsNullOrWhiteSpace(busca))
        {
            consulta = consulta.Where(u =>
                u.Nome.Contains(busca) ||
                u.Email.Contains(busca) ||
                (u.Aluno != null &&
                    u.Aluno.IdCursoNavigation.Nome.Contains(busca))
            );
        }

        // Filtra pelo curso selecionado
        if (idCurso.HasValue)
        {
            consulta = consulta.Where(u =>
                u.Aluno != null &&
                u.Aluno.IdCurso == idCurso.Value);
        }

        // Filtra pelo tipo usuário
        if (tipoUsuario == "Aluno")
        {
            consulta = consulta.Where(u => u.Aluno != null);
        }
        else if (tipoUsuario == "Administrador")
        {
            consulta = consulta.Where(u => u.Administrador != null);
        }

        // Filtra pelo status do usuário
        if (excluido.HasValue)
        {
            consulta = consulta.Where(u => u.Excluido == excluido.Value);
        }

        // Carrega os cursos dsponíveis para o filtro
        await CarregarCursos();

        // Mantém os valores preenchidos nos campos de busca e filtros
        ViewBag.Busca = busca;
        ViewBag.IdCurso = idCurso;
        ViewBag.TipoUsuario = tipoUsuario;
        ViewBag.Excluido = excluido;

        // Executa a consulta e ordena os usuários pelo nome
        var usuarios = await consulta
            .OrderBy(u => u.Nome)
            .ToListAsync();

        // Retorna a visualização da index(listagem de usuários), com os usuários encontrados (com filtro ou não).
        return View(usuarios);
    }

    [HttpPost]
    public async Task<IActionResult> Excluir(int id)
    {
        // Obtem o ID do usuário autenticado
        var idUsuarioLogado = User.FindFirstValue(ClaimTypes.NameIdentifier);

        // Impede que o adm exclua a própria conta
        if (idUsuarioLogado == id.ToString())
        {
            TempData["Erro"] = "Você não pode excluir sua própria conta";

            return RedirectToAction("Index");
        }

        // Busca usuário pelo ID
        var usuario = await _context.Usuario.FirstOrDefaultAsync(u => u.IdUsuario == id);

        // Verifica se o usuário existe
        if (usuario == null)
        {
            return NotFound();
        }

        // Realiza a exclusão lógica do usuário
        usuario.Excluido = true;

        // Salva a alteração no banco de dados
        await _context.SaveChangesAsync();

        // Define a mensagem de sucesso
        TempData["Sucesso"] = "Usuário excluido com sucesso";

        // Redireciona para a listagem de usuários.
        return RedirectToAction("Index");
    }

    // Carrega o formulário de edição do usuário
    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        // Buca o usuário e seus relacionamentos
        var usuario = await _context.Usuario
            .Include(u => u.Aluno)
            .Include(u => u.Administrador)
            .FirstOrDefaultAsync(u => u.IdUsuario == id);

        // Verifica se o usuário existe
        if (usuario == null)
        {
            return NotFound();
        }

        // Carrega os cursos disponíveis
        await CarregarCursos();

        var model = new EditarUsuarioViewModel
        {
            IdUsuario = usuario.IdUsuario,
            Nome = usuario.Nome,
            Email = usuario.Email,
            CaminhoFoto = usuario.CaminhoFoto,

            TipoUsuario = usuario.Administrador != null
                ? "Administrador"
                : "Aluno",

            Celular = usuario.Aluno?.Celular,
            DataNascimento = usuario.Aluno?.DataNascimento,
            Matricula = usuario.Aluno?.Matricula,
            IdCurso = usuario.Aluno?.IdCurso,

            NIF = usuario.Administrador?.NIF
        };

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Editar(EditarUsuarioViewModel model)
    {
        // Buca o usuário e seus relacionamentos
        var usuario = await _context.Usuario
            .Include(u => u.Aluno)
            .Include(u => u.Administrador)
            .FirstOrDefaultAsync(u => u.IdUsuario == model.IdUsuario);

        // Verifica se o usuário existe
        if (usuario == null)
        {
            return NotFound();
        }

        // Obtem o tipo de usuário diretamente do banco de dados
        model.TipoUsuario = usuario.Administrador != null
            ? "Administrador"
            : "Aluno";

        // Mantem o caminho da foto atual
        model.CaminhoFoto = usuario.CaminhoFoto;

        bool emailExiste = await _context.Usuario
            .AnyAsync(u =>
                u.Email == model.Email &&
                u.IdUsuario != model.IdUsuario
            );

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este e-mail já está cadastrado");
        }

        // Valida os dados específicos do aluno
        if (usuario.Aluno != null)
        {
            if (string.IsNullOrWhiteSpace(model.Matricula))
            {
                ModelState.AddModelError("Matricula", "Informe a matrícula");
            }
            else
            {
                // Verifica se a matrícula pertence a outro aluno
                bool matriculaExiste = await _context.Aluno
                    .AnyAsync(a =>
                        a.Matricula == model.Matricula &&
                        a.IdAluno != model.IdUsuario
                    );

                if (matriculaExiste)
                {
                    ModelState.AddModelError("Matricula", "Esta matrícula já está cadastrada");
                }
            }

            // Valida a data de nascimento
            if (!model.DataNascimento.HasValue)
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida");
            }
            else if (model.DataNascimento.Value >= DateOnly.FromDateTime(DateTime.Now))
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida.");
            }

            // Verifica se o curso selecionado existe
            bool cursoExiste = await _context.Curso.AnyAsync(c => c.IdCurso == model.IdCurso);

            if (!cursoExiste)
            {
                ModelState.AddModelError("IdCurso", "Selecione um curso válido");
            }
        }

        // Valida os dados específicos do administrador
        if (usuario.Administrador != null)
        {
            if (string.IsNullOrWhiteSpace(model.NIF))
            {
                ModelState.AddModelError("NIF", "Informe o NIF.");
            }
            else
            {
                // Verifica se o NIF pertence a outro administrador
                bool nifExiste = await _context.Administrador
                    .AnyAsync(a =>
                        a.NIF == model.NIF &&
                        a.IdAdministrador != model.IdUsuario
                    );

                if (nifExiste)
                {
                    ModelState.AddModelError("NIF", "Este NIF já está cadastrado");
                }
            }
        }

        // verifica a extensão da imagem
        if (model.Foto != null)
        {
            // obtém a extensão do arquivo e converte para letras minúsculas.
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            string[] extensoesPermitidas = { ".jpg", ".jpeg", ".png", ".webp" };

            // Verifica se a extensão do arquivo está entre as permitidas
            // Contains(extensao) -> verifica se determinado valor está dentro do array, retorna true ou false.
            if (!extensoesPermitidas.Contains(extensao))
            {
                ModelState.AddModelError("Foto", "Formato de imagem inválido");
            }
        }

        // Verifica se existem erros de validação
        if (!ModelState.IsValid)
        {
            // temos que carregar os cursos novamente, pois o viewbag não mantém os dados entre as requisições
            // para preencher o select novamente, precisamos chamar CarregarCursos(); novamente
            await CarregarCursos();
            return View(model);
        }

        // Atualiza os dados do usuário
        usuario.Nome = model.Nome;
        usuario.Email = model.Email;

        // Atualiza a senha somente se uma nova senha for informada
        if (!string.IsNullOrWhiteSpace(model.Senha))
        {
            usuario.Senha = _passwordHasher.HashPassword(usuario, model.Senha);
        }

        // Atualiza dados específicos do aluno
        if (usuario.Aluno != null)
        {
            usuario.Aluno.Celular = model.Celular;
            usuario.Aluno.DataNascimento = model.DataNascimento!.Value;
            usuario.Aluno.Matricula = model.Matricula!;
            usuario.Aluno.IdCurso = model.IdCurso!.Value;
        }

        // Atualiza dados específicos do adm
        if (usuario.Administrador != null)
        {
            usuario.Administrador.NIF = model.NIF!;
        }

        // verifica se uma foto foi enviada
        if (model.Foto != null)
        {
            // Define a pasta onde as fotos serão armazenadas
            // _environment.WebRootPath: retorna o caminho físico da pasta wwwroot
            // Path.Combine(): combina as partes do caminho, utilizando os separadores adequados do sistema operacional.
            // "imgs", "usuarios" -> são as subpastas onde as imagens serão armazenadas.
            var pasta = Path.Combine(_environment.WebRootPath, "imgs", "usuarios");

            // Cria a pasta caso ela não exista
            Directory.CreateDirectory(pasta);

            // Obtém a extensão da imagem (que já validamos antes)
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            // gera um nome único para a imagem
            var nomeArquivo = Guid.NewGuid().ToString() + extensao;

            // Monta o caminho completo do arquivo
            var caminho = Path.Combine(pasta, nomeArquivo);

            // Salva a imagem
            // FileStream: classe utilizada para realizar operações de leitura e escrita em arquivos
            // FileMode.Create: cria um novo arquivo ou sobrescreve um arquivo existente
            using (var stream = new FileStream(caminho, FileMode.Create))
            {
                // CopyToAsync(stream): copia o conteúdo da foto (que o usuário enviou: model.Foto) enviada para o arquivo
                await model.Foto.CopyToAsync(stream);
            }

            // Define o caminho da foto no banco de dados
            usuario.CaminhoFoto = "/imgs/usuarios/" + nomeArquivo;
        }

        // Salva as alterações do banco de dados 
        await _context.SaveChangesAsync();

        TempData["Sucesso"] = "Usuário atualizado com sucesso";

        // Redireciona para a listagem de usuários.
        return RedirectToAction("Index");
    }

}